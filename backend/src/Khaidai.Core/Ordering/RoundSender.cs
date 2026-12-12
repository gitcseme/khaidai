using System.Diagnostics;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>A Cart line: a Menu Item with the Options picked for it, a quantity and an optional note.</summary>
public sealed record LineToSend(Guid MenuItemId, int Quantity, IReadOnlyList<Guid> OptionIds, string? Note)
{
    /// <summary>The note as the Guest meant it: trimmed, and a blank one is none.</summary>
    public string? CleanNote => string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();

    /// <summary>Why these lines can't be a Cart or a Round, whatever is on the Menu; null when they can.</summary>
    public static Refusal? WhyNot(IReadOnlyCollection<LineToSend> lines) =>
        lines.Any(l => l.Quantity < 1) ? Refusal.Invalid("Every line needs a quantity of at least 1.")
        : lines.Any(l => l.CleanNote?.Length > RoundLine.MaxNoteLength)
            ? Refusal.Invalid($"A note has at most {RoundLine.MaxNoteLength} characters.")
        : null;

    /// <summary>The most lines a Guest sends in one Round.</summary>
    public const int MaxLinesPerRound = 30;

    /// <summary>The highest quantity a Guest sends on one line.</summary>
    public const int MaxQuantityPerLine = 20;

    /// <summary>The limits' names in a refusal, so the Guest app says them in the Guest's own words.</summary>
    public const string LinesPerRoundLimit = "LinesPerRound";

    public const string QuantityPerLineLimit = "QuantityPerLine";

    /// <summary>
    /// Why a Guest can't send these lines as one Round, beyond <see cref="WhyNot"/>: so no phone floods the Kitchen.
    /// Staff, sending for Guests, aren't held to it. Null when they can.
    /// </summary>
    public static Refusal? WhyNotFromGuest(IReadOnlyCollection<LineToSend> lines) =>
        lines.Count > MaxLinesPerRound
            ? Refusal.Invalid(
                $"A Round has at most {MaxLinesPerRound} lines. Send the rest in another Round.",
                LinesPerRoundLimit)
        : lines.Any(l => l.Quantity > MaxQuantityPerLine)
            ? Refusal.Invalid($"A line has a quantity of at most {MaxQuantityPerLine}.", QuantityPerLineLimit)
        : null;
}

/// <summary>
/// A Round the Kitchen has; <paramref name="IsNew"/> is false when a retry finds it sent already. <paramref name="Visit"/>
/// is the Table's visit, whose phones see it.
/// </summary>
public sealed record SentRound(Round Round, bool IsNew, TableVisit Visit);

/// <summary>
/// Receives a Round for a Table: from a Guest phone seated there, or from Staff for Guests without a phone. Either
/// way the same rules hold, and the unit of work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class RoundSender(KhaidaiDb db, OrderableMenu orderable, TableJoining joining, TimeProvider clock)
{
    private const int MaxSaveAttempts = 5;

    private const string RoundIdConstraint = "PK_Rounds";

    private const string UsedRoundId = "That Round id was already used.";

    /// <summary>
    /// Sends a Round from a Guest phone at the Table with this key, from <paramref name="ipAddress"/> (empty when
    /// unknown). A phone sends at most 1 Round every 5 seconds from one network. Only a seated phone sends one, but a
    /// retry of a Round the Kitchen has already is answered first, whether the phone is still seated or not.
    /// </summary>
    public async Task<Outcome<SentRound>> Send(
        string tableKey,
        Guid roundId,
        string deviceToken,
        string ipAddress,
        IReadOnlyList<LineToSend> lines)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);

        var existing = await FindRound(roundId);
        if (existing is not null)
        {
            return AlreadySent(existing, table);
        }

        // Only a phone seated at the Table, which entered its Table Code, orders to it. Seated here, not by the
        // endpoint, so a retry of a Round sent already finds it, even once the phone is no longer seated.
        if (await joining.Seat(table, deviceToken) is not Outcome<SeatedPhone>.Done { Value: var seated })
        {
            return TableJoining.NotJoined;
        }

        var phone = seated.Phone;
        if (LineToSend.WhyNotFromGuest(lines) is { } overLimit)
        {
            return overLimit;
        }

        return await Receive(
            table,
            roundId,
            lines,
            round =>
            {
                round.DeviceToken = deviceToken;
                round.GuestName = phone.Name;
            },
            async now =>
            {
                // Checked last, so a Round refused for anything else doesn't make the phone wait.
                if ((await LockLastRound(deviceToken, ipAddress)).Send(now) is { } tooSoon)
                {
                    return tooSoon;
                }

                // What the phone was picking is now this Round: the rest of the Table sees it move over at once.
                // After a retry clears what was tracked, the phone is read again.
                phone = await joining.PhoneAt(table, deviceToken) ?? phone;
                phone.Cart = [];

                return null;
            },
            whenVisitMoved: TableJoining.NotJoined);
    }

    /// <summary>
    /// When the phone last sent a Round to this Restaurant from this address, started at never the first time, and
    /// locked: two Rounds the phone sends at once are counted one after the other. Runs in the save's transaction.
    /// </summary>
    private async Task<LastRoundFromPhone> LockLastRound(string deviceToken, string ipAddress)
    {
        // Locked by hand, unlike TableCodeGuesses: RowLocks finds a row by one column, and this one has a two-column
        // key. Locked before it is loaded, as RowLocks does, so the row read is the latest committed one.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "LastRoundsFromPhones" ("Id", "RestaurantId", "DeviceToken", "IpAddress")
            VALUES ({Guid.CreateVersion7()}, {db.RestaurantId}, {deviceToken}, {ipAddress})
            ON CONFLICT ("RestaurantId", "DeviceToken", "IpAddress") DO NOTHING
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM "LastRoundsFromPhones"
            WHERE "RestaurantId" = {db.RestaurantId} AND "DeviceToken" = {deviceToken} AND "IpAddress" = {ipAddress}
            FOR UPDATE
            """);

        return await db.LastRoundsFromPhones.SingleAsync(l => l.DeviceToken == deviceToken && l.IpAddress == ipAddress);
    }

    /// <summary>
    /// Sends a Round from the Staff app to a Table of the Restaurant, for its Guests without a phone or data; the
    /// phones show it "by Staff". No Table with this id: not found.
    /// </summary>
    public async Task<Outcome<SentRound>> SendForGuests(
        Guid tableId,
        Guid roundId,
        StaffHand by,
        IReadOnlyList<LineToSend> lines)
    {
        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        var existing = await FindRound(roundId);
        if (existing is not null)
        {
            return AlreadySent(existing, table);
        }

        return await Receive(
            table,
            roundId,
            lines,
            round =>
            {
                round.SentByStaffId = by.StaffMemberId;
                round.SentByStaffName = by.Name;
            },
            _ => Task.FromResult<Refusal?>(null),
            whenVisitMoved: null);
    }

    /// <summary>
    /// Freezes the lines into a new Round from <paramref name="sentBy"/>, opening the Table's Order if none is open.
    /// <paramref name="alsoSave"/> adds what changes with it, inside the save's transaction, or refuses the Round; it
    /// runs again on every attempt. Should the Table have moved on to a new visit meanwhile (its Bill was paid), it is
    /// refused with <paramref name="whenVisitMoved"/>, or, with none, lands on the new visit.
    /// </summary>
    private async Task<Outcome<SentRound>> Receive(
        Table table,
        Guid roundId,
        IReadOnlyList<LineToSend> lines,
        Action<Round> sentBy,
        Func<DateTimeOffset, Task<Refusal?>> alsoSave,
        Refusal? whenVisitMoved)
    {
        if (lines.Count == 0)
        {
            return Refusal.Invalid("A Round needs at least one line.");
        }

        if (LineToSend.WhyNot(lines) is { } whyNot)
        {
            return whyNot;
        }

        var ids = lines.Select(l => l.MenuItemId).Distinct().ToList();
        IReadOnlyDictionary<Guid, MenuItem> items;
        switch (await orderable.FindOrderable(ids))
        {
            case Outcome<IReadOnlyDictionary<Guid, MenuItem>>.Refused refused:
                return refused.Refusal;
            case Outcome<IReadOnlyDictionary<Guid, MenuItem>>.Done done:
                items = done.Value;
                break;
            default:
                throw new UnreachableException();
        }

        var frozen = new List<RoundLine>();
        foreach (var line in lines)
        {
            switch (items[line.MenuItemId].Pick(line.OptionIds))
            {
                case Outcome<PickedItem>.Refused refused:
                    return refused.Refusal;
                case Outcome<PickedItem>.Done { Value: var picked }:
                    frozen.Add(FreezeLine(picked, line, frozen.Count));
                    break;
            }
        }

        var now = clock.GetUtcNow();
        var round = new Round
        {
            Id = roundId,
            RestaurantId = table.RestaurantId,
            SentAt = now,
            Lines = frozen,
        };
        sentBy(round);

        // Two phones can send the first Round at the same moment, and a phone can retry a Round
        // before the first attempt has answered; unique indexes settle both, and we try again.
        // Each retry sees the winner's Order or Round, so it settles within a couple of attempts.
        for (var attempt = 1; ; attempt++)
        {
            // Paying the Bill locks the Table too: a Round lands on the Order before its Bill is worked out, or after
            // it closed, on the Table's next visit; never on an Order being paid.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Tables.Lock(t => t.Id, table.Id);
            var visitId = await db.Tables.Where(t => t.Id == table.Id).Select(t => t.VisitId).SingleAsync();
            if (visitId != table.VisitId && whenVisitMoved is not null)
            {
                return whenVisitMoved;
            }

            var order = await OpenOrderOf(table, visitId, now);
            round.OrderId = order.Id;

            // The Table has ordered again: the Order is no longer Idle, and the idle limit counts from now.
            order.TookRound();
            db.Rounds.Add(round);
            if (await alsoSave(now) is { } refused)
            {
                // A copy of this same Round, sent at the same moment, may have just won: then it is sent, not refused.
                return await FindRound(roundId) is { } sent ? AlreadySent(sent, table) : refused;
            }

            try
            {
                await db.SaveChangesAsync();
                await transaction.CommitAsync();

                return new SentRound(round, IsNew: true, new TableVisit(visitId));
            }
            catch (DbUpdateException e) when (e.UniqueViolation() is { } unique && attempt < MaxSaveAttempts)
            {
                // The failed save ended the transaction's use; what follows reads outside it.
                await transaction.RollbackAsync();
                db.ChangeTracker.Clear();

                var existing = await FindRound(roundId);
                if (existing is not null)
                {
                    return AlreadySent(existing, table);
                }

                // The id is taken, yet no Round of this Restaurant has it: another Restaurant's Round does.
                if (unique.ConstraintName == RoundIdConstraint)
                {
                    return Refusal.Invalid(UsedRoundId);
                }
            }
        }
    }

    /// <summary>The line as it stays: its texts and prices copied, so later Menu edits never reach it.</summary>
    private static RoundLine FreezeLine(PickedItem picked, LineToSend line, int position)
    {
        var item = picked.Item;
        var id = Guid.CreateVersion7();

        return new RoundLine
        {
            Id = id,
            RestaurantId = item.RestaurantId,
            Position = position,
            MenuItemId = item.Id,
            NameEn = item.Name.En,
            NameBn = item.Name.Bn,
            UnitPricePoisha = picked.UnitPricePoisha,
            Quantity = line.Quantity,
            Note = line.CleanNote,
            Options = picked.Options
                .Select((option, optionPosition) => new RoundLineOption
                {
                    Id = Guid.CreateVersion7(),
                    RestaurantId = item.RestaurantId,
                    RoundLineId = id,
                    Position = optionPosition,
                    OptionId = option.Id,
                    NameEn = option.Name.En,
                    NameBn = option.Name.Bn,
                    PriceAdditionPoisha = option.PriceAdditionPoisha,
                })
                .ToList(),
        };
    }

    /// <summary>The Table's open Order; with none open, a new one on its current visit.</summary>
    private async Task<Order> OpenOrderOf(Table table, Guid visitId, DateTimeOffset now)
    {
        var order = await db.Orders.OpenAt(table.Id).SingleOrDefaultAsync();
        if (order is not null)
        {
            return order;
        }

        order = Order.OpenAt(table, visitId, now);
        db.Orders.Add(order);

        return order;
    }

    private Task<Round?> FindRound(Guid roundId) =>
        db.Rounds
            .Include(r => r.Lines)
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == roundId);

    private Outcome<SentRound> AlreadySent(Round existing, Table table) =>
        db.Orders.Any(o => o.Id == existing.OrderId && o.TableId == table.Id)
            ? new SentRound(existing, IsNew: false, new TableVisit(table.VisitId))
            : Refusal.Invalid(UsedRoundId);
}
