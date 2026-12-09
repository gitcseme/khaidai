namespace Khaidai.Core;

/// <summary>
/// A job the worker runs on a schedule (Hangfire, in the worker), such as raising late Rounds. Plumbing only: each
/// job lives in its module and works through the injectable clock, so tests move the clock and run the due jobs
/// themselves instead of waiting.
/// </summary>
public interface IScheduledJob
{
    /// <summary>The job's name in the worker's schedule; stable, as Hangfire keys the recurring job by it.</summary>
    string Name { get; }

    /// <summary>When it runs, as a cron expression with seconds, such as "*/15 * * * * *".</summary>
    string Cron { get; }

    /// <summary>Does whatever has fallen due by now.</summary>
    Task Run(CancellationToken cancellationToken);
}
