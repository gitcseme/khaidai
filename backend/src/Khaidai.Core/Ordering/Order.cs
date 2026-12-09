using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>A Table's whole visit: opened by its first Round, closed when its Bill is paid or the Table is cleared.</summary>
public sealed class Order : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid TableId { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>
    /// When it was flagged as an Idle Order: open with no new Round for longer than the idle limit. A new Round
    /// clears the flag; nothing closes the Order by itself.
    /// </summary>
    public DateTimeOffset? FlaggedIdleAt { get; set; }

    /// <summary>
    /// When a phone at the Table first asked for the Bill: the Table lights up for Waiters, Cashiers and Managers,
    /// and every phone shows that Staff are coming. Rounds can still be sent until the Bill is paid.
    /// </summary>
    public DateTimeOffset? BillRequestedAt { get; set; }
}
