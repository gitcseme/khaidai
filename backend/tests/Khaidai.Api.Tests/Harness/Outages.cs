using System.Collections.Concurrent;
using Khaidai.Core.Media;
using Microsoft.Extensions.Logging;

namespace Khaidai.Api.Tests.Harness;

// ---- When something outside Khaidai fails: the media store refusing a delete, and what the log says of it ----

/// <summary>The media store, able to fail as object storage might: it refuses deletes while a test says so.</summary>
public sealed class UnreliableMediaStore(IMediaStore store) : IMediaStore
{
    private volatile bool _refusesDeletes;

    /// <summary>Every delete fails until the returned outage is disposed.</summary>
    public IDisposable RefuseDeletes()
    {
        _refusesDeletes = true;

        return new Outage(() => _refusesDeletes = false);
    }

    public Task Put(string key, byte[] content, CancellationToken cancellationToken = default) =>
        store.Put(key, content, cancellationToken);

    public Task<Stream?> Open(string key, CancellationToken cancellationToken = default) =>
        store.Open(key, cancellationToken);

    public Task Delete(string key, CancellationToken cancellationToken = default) =>
        _refusesDeletes
            ? Task.FromException(new IOException($"The media store refused to delete {key}."))
            : store.Delete(key, cancellationToken);

    private sealed class Outage(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}

/// <summary>One warning or error the backend logged.</summary>
public sealed record LoggedWarning(string Message, Exception? Exception);

/// <summary>The warnings and errors the backend logs, as whoever runs Khaidai would find them.</summary>
public sealed class WarningLog : ILoggerProvider
{
    private readonly ConcurrentQueue<LoggedWarning> _warnings = new();

    public IReadOnlyCollection<LoggedWarning> Warnings => _warnings;

    public ILogger CreateLogger(string categoryName) => new Logger(_warnings);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<LoggedWarning> warnings) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Warning or LogLevel.Error or LogLevel.Critical;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                warnings.Enqueue(new LoggedWarning(formatter(state, exception), exception));
            }
        }
    }
}
