using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

public sealed record LineToSend(Guid MenuItemId, int Quantity);

public abstract record SendRoundResult
{
    public sealed record Sent(Round Round, bool IsNew) : SendRoundResult;

    public sealed record TableNotFound : SendRoundResult;

    public sealed record Rejected(string Reason) : SendRoundResult;
}

/// <summary>Receives a Round from a Guest phone at a Table.</summary>
public sealed class RoundSender(KhaidaiDb db, TimeProvider clock)
{
    private const int MaxSaveAttempts = 5;

    private const string RoundIdConstraint = "PK_Rounds";

    public async Task<SendRoundResult> Send(
        string tableKey,
        Guid roundId,
        string deviceToken,
        IReadOnlyList<LineToSend> lines)
    {
        if (!await db.ScopeToRestaurantOfTable(tableKey))
        {
            return new SendRoundResult.TableNotFound();
        }

        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);

        var existing = await FindRound(roundId);
        if (existing is not null)
        {
            return AlreadySent(existing, table.Id);
        }

        if (lines.Count == 0)
        {
            return new SendRoundResult.Rejected("A Round needs at least one line.");
        }

        if (lines.Any(l => l.Quantity < 1))
        {
            return new SendRoundResult.Rejected("Every line needs a quantity of at least 1.");
        }

        var ids = lines.Select(l => l.MenuItemId).Distinct().ToList();
        var items = await db.MenuItems
            .Where(m => ids.Contains(m.Id) && !m.Hidden)
            .ToDictionaryAsync(m => m.Id);

        if (items.Count != ids.Count)
        {
            return new SendRoundResult.Rejected("A line is not on this Restaurant's Menu.");
        }

        var now = clock.GetUtcNow();
        var round = new Round
        {
            Id = roundId,
            RestaurantId = table.RestaurantId,
            DeviceToken = deviceToken,
            SentAt = now,
            Lines = lines.Select((line, position) => FreezeLine(line, position, items[line.MenuItemId])).ToList(),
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

                return new SendRoundResult.Sent(round, IsNew: true);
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
                    return new SendRoundResult.Rejected("That Round id was already used.");
                }
            }
        }
    }

    private static RoundLine FreezeLine(LineToSend line, int position, MenuItem item) => new()
    {
        Id = Guid.CreateVersion7(),
        RestaurantId = item.RestaurantId,
        Position = position,
        MenuItemId = item.Id,
        NameEn = item.Name.En,
        NameBn = item.Name.Bn,
        UnitPricePoisha = item.PricePoisha,
        Quantity = line.Quantity,
    };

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

    private SendRoundResult AlreadySent(Round existing, Guid tableId) =>
        db.Orders.Any(o => o.Id == existing.OrderId && o.TableId == tableId)
            ? new SendRoundResult.Sent(existing, IsNew: false)
            : new SendRoundResult.Rejected("That Round id was already used.");
}
