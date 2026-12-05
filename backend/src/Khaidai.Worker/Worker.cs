using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Worker;

/// <summary>
/// The worker process runs scheduled jobs and media processing (Hangfire arrives in ticket #11).
/// For now it only proves it can reach the database.
/// </summary>
public sealed class Worker(IServiceScopeFactory scopes, ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();

        var restaurants = await db.Restaurants.CountAsync(stoppingToken);

        logger.LogInformation("Khaidai worker connected to the database ({Count} Restaurants).", restaurants);
    }
}
