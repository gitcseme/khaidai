using Khaidai.Core.Sessions;

namespace Khaidai.Core.Admin;

/// <summary>A Khaidai Admin signed in on one device, kept on the server; the device keeps only a token.</summary>
public sealed class AdminSession : ServerSession
{
    /// <summary>From sign-in, without sliding: cross-tenant access asks for the password and code daily.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    public Guid KhaidaiAdminId { get; set; }

    public static (AdminSession Session, SessionStarted Started) Start(Guid adminId, DateTimeOffset now)
    {
        var session = new AdminSession { KhaidaiAdminId = adminId };

        return (session, session.Begin(now, Lifetime));
    }
}
