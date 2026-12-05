using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

public sealed record KitchenRoundView(
    Guid Id,
    Guid OrderId,
    string Table,
    DateTimeOffset SentAt,
    IReadOnlyList<KitchenLineView> Lines);

public sealed record KitchenLineView(string Name, int Quantity, long UnitPricePoisha);

/// <summary>What the Kitchen screen shows: every Round of the Restaurant's open Orders, oldest first.</summary>
public sealed class KitchenQueue(KhaidaiDb db)
{
    public async Task<IReadOnlyList<KitchenRoundView>?> RoundsFor(string restaurantSlug)
    {
        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Slug == restaurantSlug);
        if (restaurant is null)
        {
            return null;
        }

        var rows = await (
                from round in db.Rounds.Include(r => r.Lines)
                join order in db.Orders on round.OrderId equals order.Id
                join table in db.Tables on order.TableId equals table.Id
                where round.RestaurantId == restaurant.Id && order.ClosedAt == null
                orderby round.SentAt
                select new { Round = round, TableLabel = table.Label })
            .ToListAsync();

        return rows
            .Select(row => ToView(row.Round, row.TableLabel))
            .ToList();
    }

    private static KitchenRoundView ToView(Round round, string tableLabel)
    {
        var lines = round.Lines
            .OrderBy(l => l.Position)
            .Select(l => new KitchenLineView(l.NameEn, l.Quantity, l.UnitPricePoisha))
            .ToList();

        return new KitchenRoundView(round.Id, round.OrderId, tableLabel, round.SentAt, lines);
    }
}
