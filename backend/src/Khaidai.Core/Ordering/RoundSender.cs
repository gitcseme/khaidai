using System.Diagnostics;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>A Cart line: a Menu Item with the Options picked for it, a quantity and an optional note.</summary>
public sealed record LineToSend(Guid MenuItemId, int Quantity, IReadOnlyList<Guid> OptionIds, string? Note);

/// <summary>A Round the Kitchen has; <paramref name="IsNew"/> is false when a retry finds it sent already.</summary>
public sealed record SentRound(Round Round, bool IsNew);

/// <summary>Receives a Round from a Guest phone at a Table.</summary>
public sealed class RoundSender(KhaidaiDb db, OrderableMenu orderable, TableJoining joining, TimeProvider clock)
{
    private const int MaxSaveAttempts = 5;

    private const string RoundIdConstraint = "PK_Rounds";

    private const string UsedRoundId = "That Round id was already used.";

    /// <summary>Sends a Round from the Table with this key; the unit of work is scoped to its Restaurant already.</summary>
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
            return AlreadySent(existing, table.Id);
        }

        // Only a phone seated at the Table, which entered its Table Code, orders to it.
        if (!await joining.IsJoined(table, deviceToken))
        {
            return TableJoining.NotJoined;
        }

        if (lines.Count == 0)
        {
            return Refusal.Invalid("A Round needs at least one line.");
        }

        if (lines.Any(l => l.Quantity < 1))
        {
            return Refusal.Invalid("Every line needs a quantity of at least 1.");
        }

        if (lines.Any(l => Note(l)?.Length > RoundLine.MaxNoteLength))
        {
            return Refusal.Invalid($"A note has at most {RoundLine.MaxNoteLength} characters.");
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
            DeviceToken = deviceToken,
            SentAt = now,
            Lines = frozen,
        };

        // Two phones can send the first Round at the same moment, and a phone can retry a Round
        // before the first attempt has answered; unique indexes settle both, and we try again.
        // Each retry sees the winner's Order or Round, so it settles within a couple of attempts.
        for (var attempt = 1; ; attempt++)
        {
            round.OrderId = (await OpenOrderOf(table.Id, table.RestaurantId, now)).Id;
            db.Rounds.Add(round);

            try
            {
                await db.SaveChangesAsync();

                return new SentRound(round, IsNew: true);
            }
            catch (DbUpdateException e) when (e.UniqueViolation() is { } unique && attempt < MaxSaveAttempts)
            {
                db.ChangeTracker.Clear();

                existing = await FindRound(roundId);
                if (existing is not null)
                {
                    return AlreadySent(existing, table.Id);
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
            Note = Note(line),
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

    /// <summary>The note as the Guest meant it: trimmed, and a blank one is none.</summary>
    private static string? Note(LineToSend line) =>
        string.IsNullOrWhiteSpace(line.Note) ? null : line.Note.Trim();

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

    private Outcome<SentRound> AlreadySent(Round existing, Guid tableId) =>
        db.Orders.Any(o => o.Id == existing.OrderId && o.TableId == tableId)
            ? new SentRound(existing, IsNew: false)
            : Refusal.Invalid(UsedRoundId);
}
