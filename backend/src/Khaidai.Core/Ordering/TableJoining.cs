using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// Where a phone stands at a Table: <paramref name="Phone"/> while it is joined to the current visit;
/// <paramref name="Removed"/> when Staff removed it from that visit.
/// </summary>
public sealed record PhoneSeat(JoinedPhone? Phone, bool Removed, string? MovedToTableKey = null);

/// <summary>
/// A phone joins a Table by entering the Table Code Staff tell the Guests seated there; only a joined phone sends
/// Rounds to the Table. It stays joined for the Table's visit, until the visit's Order closes. Wrong codes are
/// counted per phone: 5 in a row, then 5 minutes' wait. The unit of work is scoped to the Table's Restaurant
/// already.
/// </summary>
public sealed class TableJoining(KhaidaiDb db, TimeProvider clock)
{
    public static readonly Refusal NotJoined = Refusal.NotAllowed("Enter the Table Code first. Ask Staff for it.");

    public static readonly Refusal Removed = Refusal.NotAllowed("Staff removed this phone from the Table's Order.");

    private static readonly Refusal MalformedCode = Refusal.Invalid($"A Table Code is {Table.CodeLength} digits.");

    private const string WrongCode = "Wrong Table Code. Ask Staff for it.";

    private static readonly Refusal NoName = Refusal.Invalid("Tell the Table your name.");

    private static readonly Refusal LongName =
        Refusal.Invalid($"A name has at most {JoinedPhone.MaxNameLength} characters.");

    /// <summary>The most phones joined to one Order at a time; a phone Staff removed doesn't count.</summary>
    public const int MaxPhonesPerOrder = 15;

    /// <summary>The limit's name in a refusal, so the Guest app says it in the Guest's own words.</summary>
    public const string PhonesPerOrderLimit = "PhonesPerOrder";

    private static readonly Refusal Full = Refusal.Conflict(
        $"{MaxPhonesPerOrder} phones have joined this Table already. Share a phone with someone at the Table.",
        PhonesPerOrderLimit);

    /// <summary>
    /// The phone seated at the Table with this key, for its current visit; not joined when it hasn't entered the
    /// Table Code, or Staff removed it. Every guest-facing service on a Table's Order starts from it.
    /// </summary>
    public async Task<Outcome<SeatedPhone>> Seat(string tableKey, string deviceToken) =>
        await Seat(await db.Tables.SingleAsync(t => t.Key == tableKey), deviceToken);

    /// <summary>The phone seated at the Table, for its current visit; or not joined.</summary>
    public async Task<Outcome<SeatedPhone>> Seat(Table table, string deviceToken) =>
        await PhoneAt(table, deviceToken) is { } phone ? new SeatedPhone(table, phone) : NotJoined;

    /// <summary>
    /// The phone as joined to the Table for its current visit; null when it hasn't entered the Table Code, or Staff
    /// removed it.
    /// </summary>
    public Task<JoinedPhone?> PhoneAt(Table table, string deviceToken) =>
        db.JoinedPhones.SingleOrDefaultAsync(p =>
            p.TableId == table.Id && p.VisitId == table.VisitId && p.DeviceToken == deviceToken && p.RemovedAt == null);

    /// <summary>
    /// Where the phone stands at the Table with this key: joined to its current visit, removed from it by Staff, or
    /// neither.
    /// </summary>
    public async Task<PhoneSeat> SeatAt(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await PhoneAt(table, deviceToken) is { } phone)
        {
            return new PhoneSeat(phone, Removed: false);
        }

        return new PhoneSeat(null, await WasRemoved(table, deviceToken), await MovedTo(table, deviceToken));
    }

    /// <summary>
    /// The key of the Table that the phone's open Order was moved to, when the phone isn't joined here: it is joined
    /// to that Table's current visit, whose Order Staff moved. Null otherwise.
    /// </summary>
    private Task<string?> MovedTo(Table table, string deviceToken) =>
        (
            from phone in db.JoinedPhones
            join seated in db.Tables on phone.TableId equals seated.Id
            join order in db.Orders.Open() on seated.Id equals order.TableId
            where phone.DeviceToken == deviceToken
                && phone.RemovedAt == null
                && phone.TableId != table.Id
                && seated.VisitId == phone.VisitId
                && seated.DeletedAt == null
                && order.MovedAt != null
                && order.VisitId == phone.VisitId
            orderby phone.JoinedAt descending
            select seated.Key)
        .FirstOrDefaultAsync();

    /// <summary>Whether Staff removed the phone from the Table's current visit, so it can't rejoin it.</summary>
    public Task<bool> WasRemoved(Table table, string deviceToken) =>
        db.JoinedPhones.AnyAsync(p =>
            p.TableId == table.Id && p.VisitId == table.VisitId && p.DeviceToken == deviceToken && p.RemovedAt != null);

    /// <summary>
    /// Joins the phone to the Table, under the display name its Guest picked, if <paramref name="code"/> is its
    /// current Table Code; a wrong one counts toward the phone's lockout. Joining again only changes the name.
    /// </summary>
    public async Task<Outcome<JoinedPhone>> Join(string tableKey, string deviceToken, string code, string? name)
    {
        // A missing name never counts as a wrong Table Code.
        name = name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return NoName;
        }

        if (name.Length > JoinedPhone.MaxNameLength)
        {
            return LongName;
        }

        if (code.Length != Table.CodeLength || !code.All(char.IsAsciiDigit))
        {
            return MalformedCode;
        }

        // The phone's tries are counted one after another, however many it sends at once.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var guesses = await LockGuesses(deviceToken);
        var now = clock.GetUtcNow();

        if (guesses.Lockout.LockedAt(now) is { } lockedUntil)
        {
            return LockedOut(lockedUntil);
        }

        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);

        // A phone Staff removed doesn't come back to the same Order, whatever code it has.
        if (await WasRemoved(table, deviceToken))
        {
            return Removed;
        }

        var count = guesses.Lockout.Count(code == table.Code, now, TableCodeGuesses.Rule);

        // A right code counts even when the Table is full: it ends the phone's run of wrong ones. Then no phone is
        // joined.
        JoinedPhone? joined = null;
        if (count is LockoutCount.Right)
        {
            joined = await PhoneAt(table, deviceToken);
            if (joined is not null)
            {
                joined.Name = name;
            }
            else if (!await IsFull(table))
            {
                joined = new JoinedPhone
                {
                    Id = Guid.CreateVersion7(),
                    RestaurantId = table.RestaurantId,
                    TableId = table.Id,
                    VisitId = table.VisitId,
                    DeviceToken = deviceToken,
                    Name = name,
                    JoinedAt = now,
                };
                db.JoinedPhones.Add(joined);
            }
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return count switch
        {
            LockoutCount.Right when joined is null => Full,
            LockoutCount.Right => joined,
            LockoutCount.JustLocked locked => LockedOut(locked.Until),
            _ => Refusal.WrongCredentials(
                WrongCode,
                triesLeft: TableCodeGuesses.Rule.WrongTriesPerLockout - guesses.Lockout.WrongTries),
        };
    }

    /// <summary>
    /// Whether the Table's visit has as many phones as an Order takes. Locks the Table first, so two phones joining
    /// at once can't both take its last place.
    /// </summary>
    private async Task<bool> IsFull(Table table)
    {
        await db.Tables.Lock(t => t.Id, table.Id);

        return await db.JoinedPhones.CountAsync(p =>
            p.TableId == table.Id && p.VisitId == table.VisitId && p.RemovedAt == null) >= MaxPhonesPerOrder;
    }

    private static Refusal LockedOut(DateTimeOffset until) =>
        Refusal.LockedOut(
            "Too many wrong Table Codes. "
            + $"Wait {TableCodeGuesses.Rule.LockoutTime.TotalMinutes:0} minutes or ask Staff.",
            until);

    /// <summary>The phone's wrong tries at this Restaurant, started at none the first time, and locked.</summary>
    private async Task<TableCodeGuesses> LockGuesses(string deviceToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "TableCodeGuesses" ("Id", "RestaurantId", "DeviceToken", "WrongTries")
            VALUES ({Guid.CreateVersion7()}, {db.RestaurantId}, {deviceToken}, 0)
            ON CONFLICT ("RestaurantId", "DeviceToken") DO NOTHING
            """);

        return (await db.TableCodeGuesses.LockSingleOrDefault(g => g.DeviceToken, deviceToken))!;
    }
}
