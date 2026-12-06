using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Staff;

/// <summary>A Staff member signed in on one device; it slides on while the device is in use.</summary>
public sealed class StaffSession : ServerSession, IRestaurantOwned
{
    public static readonly TimeSpan SlidingWindow = TimeSpan.FromDays(30);

    /// <summary>How long entering the PIN again allows sensitive actions on this device.</summary>
    public static readonly TimeSpan StepUpTime = TimeSpan.FromMinutes(2);

    public Guid RestaurantId { get; set; }

    public Guid StaffMemberId { get; set; }

    /// <summary>Until when sensitive actions are allowed without the PIN again; null if never stepped up.</summary>
    public DateTimeOffset? StepUpUntil { get; set; }

    /// <summary>Creates a session and returns the token the device keeps.</summary>
    public static (StaffSession Session, SessionStarted Started) Start(StaffMember member, DateTimeOffset now)
    {
        var session = new StaffSession { RestaurantId = member.RestaurantId, StaffMemberId = member.Id };

        return (session, session.Begin(now, SlidingWindow));
    }
}
