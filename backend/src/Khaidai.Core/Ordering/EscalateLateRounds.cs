using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Ordering;

/// <summary>
/// The server raises every Round the Kitchen hasn't Accepted within its Restaurant's escalation time on Manager
/// screens, so a Round is never forgotten, even when the Kitchen device is dead. Accepting the Round takes it off
/// again. Runs every 15 seconds, so a changed escalation time, or an Accept undone, counts at once.
/// </summary>
public sealed class EscalateLateRounds(
    IDbContextFactory<KhaidaiDb> units,
    TimeProvider clock,
    ILogger<EscalateLateRounds> logger)
    : IScheduledJob
{
    public string Name => "escalate-late-rounds";

    public string Cron => "*/15 * * * * *";

    public Task Run(CancellationToken cancellationToken) =>
        ManagerAlerts.ForEachRestaurantWithOpenOrders(units, Escalate, logger, cancellationToken);

    private async Task Escalate(KhaidaiDb db)
    {
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var now = clock.GetUtcNow();
        var due = now - restaurant.EscalationTime;

        var candidates = await (
                from round in db.Rounds
                join order in db.Orders on round.OrderId equals order.Id
                where order.ClosedAt == null
                      && round.EscalatedAt == null
                      && round.VoidedAt == null
                      && round.SentAt <= due
                select round)
            .ToListAsync();

        // Whether the Kitchen has Accepted it is in its steps, which only the Round reads.
        var late = candidates.Where(r => r.Status == RoundStatus.WaitingForKitchen).ToList();
        if (late.Count == 0)
        {
            return;
        }

        late.ForEach(r => r.EscalatedAt = now);
        await db.SaveChangesAsync();
        await ManagerAlerts.Notify(db);
    }
}
