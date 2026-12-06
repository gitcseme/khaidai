namespace Khaidai.Core.Sessions;

/// <summary>A session just started: <paramref name="Token"/> goes to the device, which keeps it until <paramref name="ExpiresAt"/>.</summary>
public sealed record SessionStarted(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// One signed-in device, kept on the server. The device holds a random token in an httpOnly cookie; only the
/// token's hash is stored, so a database leak signs nobody in. Staff and Khaidai Admin sessions share this
/// plumbing only: each sign-in keeps its own table, cookie and policy (ADR 0004).
/// </summary>
public abstract class ServerSession : Entity
{
    public string TokenHash { get; set; } = "";

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Starts this session now, for <paramref name="lifetime"/>, and returns the token the device keeps.</summary>
    protected SessionStarted Begin(DateTimeOffset now, TimeSpan lifetime)
    {
        var token = SessionToken.New();

        Id = Guid.CreateVersion7();
        TokenHash = SessionToken.HashOf(token);
        StartedAt = now;
        ExpiresAt = now + lifetime;

        return new SessionStarted(token, ExpiresAt);
    }
}

/// <summary>Finding a server-side session by the token a device holds.</summary>
public static class ServerSessions
{
    /// <summary>The session behind this token, if it hasn't run out.</summary>
    public static IQueryable<T> Live<T>(this IQueryable<T> sessions, string token, DateTimeOffset now)
        where T : ServerSession
    {
        var tokenHash = SessionToken.HashOf(token);

        return sessions.Where(s => s.TokenHash == tokenHash && s.ExpiresAt > now);
    }
}
