using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// Works out every Restaurant's Popular Menu Items, every hour, from what its Tables really ordered. Over the past
/// <see cref="Window"/>, a Menu Item's score is the number of distinct paid Orders with a line of it that wasn't
/// Voided: a Cleared Order was never paid, and a Plan's picks count only once they are sent and paid. The top
/// <see cref="MaxPopular"/> with at least <see cref="MinOrders"/> each are Popular; a Hidden one never is, and a Sold
/// Out one keeps its place. A tie goes to the one ordered most recently.
/// </summary>
public sealed class RecalculatePopular(
    IDbContextFactory<KhaidaiDb> units,
    TimeProvider clock,
    IConfiguration configuration,
    ILogger<RecalculatePopular> logger)
    : IScheduledJob
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public const int MaxPopular = 5;

    public const int MinOrders = 5;

    /// <summary>The setting that runs it more often than hourly, such as in Development, so the apps show it soon.</summary>
    public const string CronSetting = "Popular:Cron";

    public string Name => "recalculate-popular";

    public string Cron => configuration[CronSetting] ?? "0 0 * * * *";

    public Task Run(CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - Window;

        // Each Restaurant with paid Orders in the window, or with Popular Menu Items that may stop being Popular.
        return RestaurantSweeps.ForEach(
            units,
            $"SELECT khaidai_restaurants_with_popular_to_rank({since}) AS \"Value\"",
            db => Rank(db, since, cancellationToken),
            logger,
            cancellationToken);
    }

    private static async Task Rank(KhaidaiDb db, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var counted =
            from round in db.Rounds
            from line in round.Lines
            join order in db.Orders on round.OrderId equals order.Id
            where line.VoidedAt == null
                  && round.VoidedAt == null
                  && order.ClearedAt == null
                  && order.PaidAt >= since
            select new { line.MenuItemId, order.Id, order.PaidAt };

        var popular = await counted
            .GroupBy(c => c.MenuItemId)
            .Select(g => new
            {
                MenuItemId = g.Key,
                Orders = g.Select(c => c.Id).Distinct().Count(),
                LastPaidAt = g.Max(c => c.PaidAt),
            })
            .Where(s => s.Orders >= MinOrders)
            .Join(OrderableMenu.ShownIn(db), s => s.MenuItemId, m => m.Id, (s, _) => s)
            .OrderByDescending(s => s.Orders)
            .ThenByDescending(s => s.LastPaidAt)
            .ThenBy(s => s.MenuItemId)
            .Take(MaxPopular)
            .Select(s => s.MenuItemId)
            .ToListAsync(cancellationToken);

        await db.MenuItems
            .Where(m => m.PopularRank != null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PopularRank, (int?)null), cancellationToken);

        for (var i = 0; i < popular.Count; i++)
        {
            var id = popular[i];
            var rank = i + 1;
            await db.MenuItems
                .Where(m => m.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.PopularRank, rank), cancellationToken);
        }
    }
}
