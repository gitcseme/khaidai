using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Planning;

/// <summary>
/// Deletes every Plan nobody has changed for <see cref="Plan.Lifetime"/>, and with it its people and their picks, so old
/// Plans don't pile up. It runs every minute, so a Plan goes within a minute of its deletion date.
/// </summary>
public sealed class DeleteExpiredPlans(
    IDbContextFactory<KhaidaiDb> units,
    TimeProvider clock,
    ILogger<DeleteExpiredPlans> logger)
    : IScheduledJob
{
    public string Name => "delete-expired-plans";

    public string Cron => "0 * * * * *";

    public Task Run(CancellationToken cancellationToken)
    {
        var expiredBefore = clock.GetUtcNow() - Plan.Lifetime;

        return RestaurantSweeps.ForEach(
            units,
            $"SELECT khaidai_restaurants_with_plans_changed_before({expiredBefore}) AS \"Value\"",
            db => db.Plans.Where(p => p.ChangedAt <= expiredBefore).ExecuteDeleteAsync(cancellationToken),
            logger,
            cancellationToken);
    }
}
