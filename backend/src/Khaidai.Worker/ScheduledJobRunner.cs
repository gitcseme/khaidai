using Hangfire;
using Hangfire.Storage;
using Khaidai.Core;

namespace Khaidai.Worker;

/// <summary>
/// Runs Khaidai's scheduled jobs on Hangfire: one recurring job for each <see cref="IScheduledJob"/> the Core
/// registers, kept under the job's name, so the schedule follows the code at every start.
/// </summary>
public sealed class ScheduledJobRunner(IEnumerable<IScheduledJob> jobs)
{
    /// <summary>
    /// Adds or updates a recurring job for every scheduled job, and removes those no scheduled job has any more, such
    /// as one renamed since.
    /// </summary>
    public static void Schedule(IServiceProvider services)
    {
        var recurring = services.GetRequiredService<IRecurringJobManager>();

        using var scope = services.CreateScope();
        var names = new HashSet<string>();
        foreach (var job in scope.ServiceProvider.GetServices<IScheduledJob>())
        {
            var name = job.Name;
            names.Add(name);
            recurring.AddOrUpdate<ScheduledJobRunner>(name, runner => runner.Run(name, CancellationToken.None), job.Cron);
        }

        using var connection = services.GetRequiredService<JobStorage>().GetConnection();
        foreach (var stale in connection.GetRecurringJobs().Where(j => !names.Contains(j.Id)))
        {
            recurring.RemoveIfExists(stale.Id);
        }
    }

    /// <summary>
    /// Runs the scheduled job with this name in Hangfire's scope for it. A failed run isn't retried: the next one is
    /// due within a minute anyway.
    /// </summary>
    [AutomaticRetry(Attempts = 0)]
    public Task Run(string name, CancellationToken cancellationToken) =>
        jobs.Single(j => j.Name == name).Run(cancellationToken);
}
