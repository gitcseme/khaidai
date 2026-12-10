using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Ordering;

/// <summary>
/// The server raises every Waiter Call nobody answered within its Restaurant's escalation time on Manager screens, so
/// a call is never forgotten. "Going", the caller cancelling, or the Order closing takes it off again. Runs every
/// 15 seconds, like <see cref="EscalateLateRounds"/>.
/// </summary>
public sealed class EscalateLateWaiterCalls(
    IDbContextFactory<KhaidaiDb> units,
    TimeProvider clock,
    ILogger<EscalateLateWaiterCalls> logger)
    : IScheduledJob
{
    public string Name => "escalate-late-waiter-calls";

    public string Cron => "*/15 * * * * *";

    public Task Run(CancellationToken cancellationToken) =>
        ManagerAlerts.ForEachRestaurant(
            units,
            $"SELECT khaidai_restaurants_with_open_waiter_calls() AS \"Value\"",
            Escalate,
            logger,
            cancellationToken);

    private async Task Escalate(KhaidaiDb db)
    {
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var now = clock.GetUtcNow();
        var due = now - restaurant.EscalationTime;

        // Only calls still ringing at a Table's current visit: one whose Order closed has nobody to go to.
        var late = await WaiterCalls.AtCurrentVisits(db)
            .Where(c => c.Call.EscalatedAt == null
                        && c.Call.GoingAt == null
                        && c.Call.CancelledAt == null
                        && c.Call.CalledAt <= due)
            .Select(c => c.Call)
            .ToListAsync();
        if (late.Count == 0)
        {
            return;
        }

        late.ForEach(c => c.EscalatedAt = now);
        await db.SaveChangesAsync();
        await ManagerAlerts.Notify(db);
    }
}
