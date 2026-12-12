using Khaidai.Core;
using Khaidai.Core.Ordering;
using Npgsql;

namespace Khaidai.Api.Modules;

/// <summary>
/// The worker's jobs raise late Rounds and Idle Orders, but the worker has no live hub: a job notifies a Postgres
/// channel instead (<see cref="ManagerAlerts.Channel"/>), with the Restaurant's id. The API listens on it and tells
/// that Restaurant's Manager screens, which then reload. A dropped connection is opened again; Manager screens
/// reload on every reconnect of their own, so a hint lost meanwhile costs nothing for long.
/// </summary>
public sealed class AlertRelay(IConfiguration configuration, IHappenings happenings, ILogger<AlertRelay> logger)
    : BackgroundService
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString(CoreServiceCollectionExtensions.ConnectionStringName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Listen(connectionString!, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Lost the alert channel; listening again in {Seconds} s.", RetryAfter.TotalSeconds);
                await Task.Delay(RetryAfter, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    private async Task Listen(string connectionString, CancellationToken stoppingToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(stoppingToken);

        connection.Notification += (_, e) =>
        {
            if (Guid.TryParse(e.Payload, out var restaurantId))
            {
                _ = Tell(restaurantId);
            }
        };

        await using (var listen = new NpgsqlCommand($"LISTEN {ManagerAlerts.Channel}", connection))
        {
            await listen.ExecuteNonQueryAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await connection.WaitAsync(stoppingToken);
        }
    }

    private async Task Tell(Guid restaurantId)
    {
        try
        {
            await happenings.Tell(new AlertsRaised(restaurantId));
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Couldn't tell the Manager screens of Restaurant {RestaurantId}.", restaurantId);
        }
    }
}
