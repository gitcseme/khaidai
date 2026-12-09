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

    /// <summary>Sends a Round from a Guest phone at the Table with this key.</summary>
    public async Task<Outcome<SentRound>> Send(
        string tableKey,
        Guid roundId,
        string deviceToken,
        IReadOnlyList<LineToSend> lines)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);

        var existing = await FindRound(roundId);
        if (existing is not null)
        {
            return AlreadySent(existing, table);
        }

        // Only a phone seated at the Table, which entered its Table Code, orders to it.
        if (await joining.PhoneAt(table, deviceToken) is not { } phone)
        {
            return TableJoining.NotJoined;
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
            async () =>
            {
                // What the phone was picking is now this Round: the rest of the Table sees it move over at once.
                // After a retry clears what was tracked, the phone is read again.
                phone = await joining.PhoneAt(table, deviceToken) ?? phone;
                phone.Cart = [];
            });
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
            () => Task.CompletedTask);
    }

    /// <summary>
    /// Freezes the lines into a new Round from <paramref name="sentBy"/>, opening the Table's Order if none is open.
    /// <paramref name="alsoSave"/> adds what changes with it; it runs again on every attempt.
    /// </summary>
    private async Task<Outcome<SentRound>> Receive(
        Table table,
        Guid roundId,
        IReadOnlyList<LineToSend> lines,
        Action<Round> sentBy,
        Func<Task> alsoSave)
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
            var order = await OpenOrderOf(table.Id, table.RestaurantId, now);
            round.OrderId = order.Id;

            // The Table has ordered again: the Order is no longer Idle, and the idle limit counts from now.
            order.FlaggedIdleAt = null;
            db.Rounds.Add(round);
            await alsoSave();

            try
            {
                await db.SaveChangesAsync();

                return new SentRound(round, IsNew: true, new TableVisit(table.VisitId));
            }
            catch (DbUpdateException e) when (e.UniqueViolation() is { } unique && attempt < MaxSaveAttempts)
            {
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

    private async Task<Order> OpenOrderOf(Guid tableId, Guid restaurantId, DateTimeOffset now)
    {
        var order = await db.Orders.SingleOrDefaultAsync(o => o.TableId == tableId && o.ClosedAt == null);
        if (order is not null)
        {
            return order;
        }

        order = new Order
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurantId,
            TableId = tableId,
            OpenedAt = now,
        };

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
