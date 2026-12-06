namespace Khaidai.Core.Admin;

/// <summary>A Khaidai Admin signed in on one device, kept on the server; the device keeps only a token.</summary>
public sealed class AdminSession : Entity
{
    /// <summary>From sign-in, without sliding: cross-tenant access asks for the password and code daily.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    public Guid KhaidaiAdminId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public static (AdminSession Session, string Token) Start(Guid adminId, DateTimeOffset now)
    {
        var token = SessionToken.New();

        var session = new AdminSession
        {
            Id = Guid.CreateVersion7(),
            KhaidaiAdminId = adminId,
            TokenHash = SessionToken.HashOf(token),
            StartedAt = now,
            ExpiresAt = now + Lifetime,
        };

        return (session, token);
    }
}
