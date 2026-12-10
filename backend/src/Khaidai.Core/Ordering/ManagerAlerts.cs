using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Ordering;

/// <param name="By">The display name of the Guest who sent it.</param>
public sealed record LateRound(Guid Id, Guid OrderId, string Table, string By, DateTimeOffset SentAt);

/// <param name="LastRoundAt">When its last Round arrived; nothing has come from the Table since.</param>
public sealed record IdleOrder(Guid Id, string Table, DateTimeOffset LastRoundAt);

/// <param name="By">The display name of the Guest who called.</param>
public sealed record LateWaiterCall(Guid Id, string Table, string By, DateTimeOffset CalledAt);

/// <summary>
/// What a Manager is told: Rounds the Kitchen didn't Accept in time, Waiter Calls nobody answered in time, and Idle
/// Orders.
/// </summary>
public sealed record AlertsView(
    IReadOnlyList<LateRound> LateRounds,
    IReadOnlyList<IdleOrder> IdleOrders,
    IReadOnlyList<LateWaiterCall> LateWaiterCalls);

/// <summary>
/// What Manager screens raise so that nothing waits unnoticed. The worker's jobs decide what is raised (see
/// <see cref="EscalateLateRounds"/>, <see cref="EscalateLateWaiterCalls"/> and <see cref="FlagIdleOrders"/>); the
/// unit of work here is scoped to the Restaurant already.
/// </summary>
public sealed class ManagerAlerts(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>
    /// The Postgres channel a job notifies, with the Restaurant's id, once it has raised something: the worker has
    /// no live hub, so the API listens on it and tells that Restaurant's Manager screens.
    /// </summary>
    public const string Channel = "khaidai_manager_alerts";

    public async Task<AlertsView> View()
    {
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var now = clock.GetUtcNow();

        // The limits count as they are now: a Manager who lengthens one takes off what it no longer covers.
        var lateSince = now - restaurant.EscalationTime;
        var idleSince = now - restaurant.IdleLimit;

        // Raised Rounds stay on the list only while they still wait: Accepting one (or Voiding it) takes it off.
        var raised = await (
                from round in db.Rounds
                join order in db.Orders on round.OrderId equals order.Id
                join table in db.Tables on order.TableId equals table.Id
                where order.ClosedAt == null
                      && round.EscalatedAt != null
                      && round.VoidedAt == null
                      && round.SentAt <= lateSince
                orderby round.SentAt
                select new { Round = round, Table = table.Label })
            .AsNoTracking()
            .ToListAsync();

        var idle = await (
                from order in db.Orders
                join table in db.Tables on order.TableId equals table.Id
                where order.ClosedAt == null && order.FlaggedIdleAt != null
                let lastRoundAt = db.Rounds.Where(r => r.OrderId == order.Id).Max(r => r.SentAt)
                where lastRoundAt <= idleSince
                orderby lastRoundAt
                select new IdleOrder(order.Id, table.Label, lastRoundAt))
            .ToListAsync();

        // Raised calls stay on the list only while they still ring at a Table's current visit: "Going", the caller
        // cancelling, or the Order closing takes them off.
        var lateCalls = await WaiterCalls.AtCurrentVisits(db)
            .Where(c => c.Call.EscalatedAt != null
                        && c.Call.GoingAt == null
                        && c.Call.CancelledAt == null
                        && c.Call.CalledAt <= lateSince)
            .OrderBy(c => c.Call.CalledAt)
            .Select(c => new LateWaiterCall(c.Call.Id, c.Table.Label, c.Call.GuestName, c.Call.CalledAt))
            .ToListAsync();

        return new AlertsView(
            raised
                .Where(r => r.Round.Status == RoundStatus.WaitingForKitchen)
                .Select(r => new LateRound(r.Round.Id, r.Round.OrderId, r.Table, r.Round.SenderName, r.Round.SentAt))
                .ToList(),
            idle,
            lateCalls);
    }

    /// <summary>Tells the Restaurant's Manager screens, once the unit of work commits, that something was raised.</summary>
    internal static Task Notify(KhaidaiDb db) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_notify({Channel}, {db.RestaurantId.ToString()})");

    /// <summary>
    /// Runs <paramref name="sweep"/> for each Restaurant with an open Order (see <see cref="ForEachRestaurant"/>).
    /// </summary>
    internal static Task ForEachRestaurantWithOpenOrders(
        IDbContextFactory<KhaidaiDb> units,
        Func<KhaidaiDb, Task> sweep,
        ILogger logger,
        CancellationToken cancellationToken) =>
        ForEachRestaurant(
            units,
            $"SELECT khaidai_restaurants_with_open_orders() AS \"Value\"",
            sweep,
            logger,
            cancellationToken);

    /// <summary>
    /// Runs <paramref name="sweep"/> for each Restaurant that <paramref name="restaurants"/> finds, each in a unit of
    /// work of its own scoped to that Restaurant (ADR 0002), inside a transaction. A Restaurant whose sweep fails is
    /// logged and left for the next run, so it never holds up the others.
    /// </summary>
    /// <param name="restaurants">
    /// A query on a database function that finds the Restaurants with something to sweep: an unscoped unit of work
    /// sees no Restaurant's rows, so the function sees across them, and tells nothing else.
    /// </param>
    internal static async Task ForEachRestaurant(
        IDbContextFactory<KhaidaiDb> units,
        FormattableString restaurants,
        Func<KhaidaiDb, Task> sweep,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        List<Guid> restaurantIds;
        await using (var lookup = await units.CreateDbContextAsync(cancellationToken))
        {
            restaurantIds = await lookup.Database.SqlQuery<Guid>(restaurants).ToListAsync(cancellationToken);
        }

        foreach (var restaurantId in restaurantIds)
        {
            try
            {
                await using var db = await units.CreateDbContextAsync(cancellationToken);
                await db.ScopeTo(restaurantId);
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                await sweep(db);

                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(
                    e,
                    "The sweep failed for Restaurant {RestaurantId}; the next run tries again.",
                    restaurantId);
            }
        }
    }
}
