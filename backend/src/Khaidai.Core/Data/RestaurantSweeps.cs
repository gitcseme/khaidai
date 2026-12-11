using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Data;

/// <summary>How the worker's jobs work through every Restaurant with something to do, one Restaurant at a time.</summary>
internal static class RestaurantSweeps
{
    /// <summary>
    /// Runs <paramref name="sweep"/> for each Restaurant that <paramref name="restaurants"/> finds, each in a unit of
    /// work of its own scoped to that Restaurant (ADR 0002), inside a transaction. A Restaurant whose sweep fails is
    /// logged and left for the next run, so it never holds up the others.
    /// </summary>
    /// <param name="restaurants">
    /// A query on a database function that finds the Restaurants with something to sweep: an unscoped unit of work
    /// sees no Restaurant's rows, so the function sees across them, and tells nothing else.
    /// </param>
    public static async Task ForEach(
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
