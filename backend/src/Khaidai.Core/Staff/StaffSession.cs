using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Khaidai.Core.Staff;

/// <summary>
/// One signed-in device, kept on the server. The device holds a random token in an httpOnly cookie;
/// only the token's hash is stored, so a database leak signs nobody in.
/// </summary>
public sealed class StaffSession : Entity
{
    public static readonly TimeSpan SlidingWindow = TimeSpan.FromDays(30);

    /// <summary>How long entering the PIN again allows sensitive actions on this device.</summary>
    public static readonly TimeSpan StepUpTime = TimeSpan.FromMinutes(2);

    public Guid StaffMemberId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Until when sensitive actions are allowed without the PIN again; null if never stepped up.</summary>
    public DateTimeOffset? StepUpUntil { get; set; }

    /// <summary>Creates a session and returns the token the device keeps.</summary>
    public static (StaffSession Session, string Token) Start(Guid staffMemberId, DateTimeOffset now)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        var session = new StaffSession
        {
            Id = Guid.CreateVersion7(),
            StaffMemberId = staffMemberId,
            TokenHash = HashOf(token),
            StartedAt = now,
            ExpiresAt = now + SlidingWindow,
        };

        return (session, token);
    }

    public static string HashOf(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
