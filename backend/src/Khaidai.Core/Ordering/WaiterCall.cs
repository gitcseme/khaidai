using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A Guest asking for Staff to come to their Table. It belongs to the Table's visit, so it follows the Order when
/// Staff move it, and ends with the visit when the Order closes. A visit has at most one open at a time: rung, and
/// neither answered with "Going" nor cancelled by its caller.
/// </summary>
public sealed class WaiterCall : Entity, IRestaurantOwned
{
    /// <summary>How long after a call is answered before a phone at the Table may call again.</summary>
    public static readonly TimeSpan CallAgainAfter = TimeSpan.FromMinutes(1);

    public Guid RestaurantId { get; set; }

    /// <summary>The Table's visit it was made on; the visit, not the Table, decides where it rings.</summary>
    public Guid VisitId { get; set; }

    /// <summary>The phone that called: only it may cancel.</summary>
    public Guid JoinedPhoneId { get; set; }

    /// <summary>Its Guest's display name, as it was then: the other phones see who called.</summary>
    public required string GuestName { get; set; }

    public DateTimeOffset CalledAt { get; set; }

    /// <summary>When a Staff member tapped "Going"; it is recorded against them, by name as it was then.</summary>
    public DateTimeOffset? GoingAt { get; set; }

    public Guid? GoingByStaffId { get; set; }

    public string? GoingByName { get; set; }

    /// <summary>When its caller cancelled it, such as after a mistaken tap.</summary>
    public DateTimeOffset? CancelledAt { get; set; }

    /// <summary>When the server raised it on Manager screens: nobody answered within the escalation time.</summary>
    public DateTimeOffset? EscalatedAt { get; set; }

    /// <summary>It still rings: nobody tapped "Going", and its caller didn't cancel it.</summary>
    public bool IsOpen => GoingAt is null && CancelledAt is null;
}
