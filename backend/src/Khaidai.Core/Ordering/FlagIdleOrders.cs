using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Ordering;

/// <summary>
/// Flags every open Order with no new Round for longer than its Restaurant's idle limit as an Idle Order, for a
/// Manager to check on. It never closes one: only a paid Bill or Clear Table does. A new Round clears the flag.
/// </summary>
public sealed class FlagIdleOrders(
    IDbContextFactory<KhaidaiDb> units,
    TimeProvider clock,
    ILogger<FlagIdleOrders> logger)
    : IScheduledJob
{
    public string Name => "flag-idle-orders";

    public string Cron => "0 * * * * *";

    public Task Run(CancellationToken cancellationToken) =>
        ManagerAlerts.ForEachRestaurantWithOpenOrders(units, Flag, logger, cancellationToken);

    private async Task Flag(KhaidaiDb db)
    {
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var now = clock.GetUtcNow();
        var due = now - restaurant.IdleLimit;

        var idle = await db.Orders
            .Where(o => o.ClosedAt == null
                        && o.FlaggedIdleAt == null
                        && db.Rounds.Where(r => r.OrderId == o.Id).Max(r => r.SentAt) <= due)
            .ToListAsync();
        if (idle.Count == 0)
        {
            return;
        }

        idle.ForEach(o => o.FlaggedIdleAt = now);
        await db.SaveChangesAsync();
        await ManagerAlerts.Notify(db);
    }
}
