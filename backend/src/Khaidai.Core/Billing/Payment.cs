using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Billing;

public enum PaymentMethod
{
    Cash,
    Card,
}

/// <summary>
/// One amount taken at the counter toward a Bill, by cash or card; a Bill is paid when its Payments add up to its
/// total. Recorded against the Staff member who took it.
/// </summary>
public sealed class Payment : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid OrderId { get; set; }

    public PaymentMethod Method { get; set; }

    public long AmountPoisha { get; set; }

    public DateTimeOffset PaidAt { get; set; }

    public Guid StaffMemberId { get; set; }

    /// <summary>Who took it, by name as it was then.</summary>
    public required string StaffName { get; set; }

    /// <summary>
    /// When a Manager reopened the paid Bill it settled: it no longer counts toward the Bill, but is kept.
    /// </summary>
    public DateTimeOffset? SetAsideAt { get; set; }
}
