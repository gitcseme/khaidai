using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A phone joins a Table by entering the Table Code Staff tell the Guests seated there; only a joined phone sends
/// Rounds to the Table. It stays joined for the Table's visit, until the visit's Order closes. Wrong codes are
/// counted per phone: 5 in a row, then 5 minutes' wait. The unit of work is scoped to the Table's Restaurant
/// already.
/// </summary>
public sealed class TableJoining(KhaidaiDb db, TimeProvider clock)
{
    public static readonly Refusal NotJoined = Refusal.NotAllowed("Enter the Table Code first. Ask Staff for it.");

    private static readonly Refusal MalformedCode = Refusal.Invalid($"A Table Code is {Table.CodeLength} digits.");

    private const string WrongCode = "Wrong Table Code. Ask Staff for it.";

    public async Task<bool> IsJoined(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);

        return await IsJoined(table, deviceToken);
    }

    /// <summary>Whether this phone entered the Table Code for the Table's current visit.</summary>
    public Task<bool> IsJoined(Table table, string deviceToken) =>
        db.JoinedPhones.AnyAsync(p =>
            p.TableId == table.Id && p.VisitId == table.VisitId && p.DeviceToken == deviceToken);

    /// <summary>
    /// Joins the phone to the Table if <paramref name="code"/> is its current Table Code; a wrong one counts toward
    /// the phone's lockout. Joining again changes nothing.
    /// </summary>
    public async Task<Outcome<Saved>> Join(string tableKey, string deviceToken, string code)
    {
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
        var count = guesses.Lockout.Count(code == table.Code, now, TableCodeGuesses.Rule);

        if (count is LockoutCount.Right && !await IsJoined(table, deviceToken))
        {
            db.JoinedPhones.Add(new JoinedPhone
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = table.RestaurantId,
                TableId = table.Id,
                VisitId = table.VisitId,
                DeviceToken = deviceToken,
                JoinedAt = now,
            });
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return count switch
        {
            LockoutCount.Right => Saved.Now,
            LockoutCount.JustLocked locked => LockedOut(locked.Until),
            _ => Refusal.WrongCredentials(
                WrongCode,
                triesLeft: TableCodeGuesses.Rule.WrongTriesPerLockout - guesses.Lockout.WrongTries),
        };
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
