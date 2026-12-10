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

    /// <summary>The Table's visit it was opened on: the phones that joined that visit keep its paid Bill.</summary>
    public Guid VisitId { get; set; }

    /// <summary>When its Payments reached the Bill's total: the Order closed then.</summary>
    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>The paid Bill's gapless serial number within the Restaurant; none until paid, and never on Clear Table.</summary>
    public int? BillNumber { get; set; }

    /// <summary>
    /// The Restaurant's VAT rate, "prices include VAT", service charge and BIN as they were when it was paid, so
    /// later changes to Settings never change a paid Bill.
    /// </summary>
    public int? PaidVatPercent { get; set; }

    public bool? PaidPricesIncludeVat { get; set; }

    public int? PaidServiceChargePercent { get; set; }

    public string? PaidRestaurantBin { get; set; }

    /// <summary>The number of the official VAT challan issued for this Bill, as the Cashier noted it.</summary>
    public string? VatChallanNumber { get; set; }

    /// <summary>The buyer's name, required with their BIN on a Bill over Tk 25,000.</summary>
    public string? BuyerName { get; set; }

    public string? BuyerBin { get; set; }

    /// <summary>
    /// The Discount a Manager applied to the whole Bill: a percentage, or a fixed amount, never both; with its
    /// reason, and who applied it.
    /// </summary>
    public int? DiscountPercent { get; set; }

    public long? DiscountAmountPoisha { get; set; }

    public string? DiscountReason { get; set; }

    public Guid? DiscountedByStaffId { get; set; }

    public string? DiscountedByName { get; set; }

    /// <summary>
    /// When a Manager Cleared the Table: the Order closed without payment and without a Bill number, for a reason,
    /// such as a walk-out or a test Order.
    /// </summary>
    public DateTimeOffset? ClearedAt { get; set; }

    public string? ClearReason { get; set; }

    public Guid? ClearedByStaffId { get; set; }

    public string? ClearedByName { get; set; }

    /// <summary>
    /// When a Manager last reopened its paid Bill, for a reason: it keeps its number, its Payments no longer count,
    /// and it is settled again at the counter. The Table stays free meanwhile.
    /// </summary>
    public DateTimeOffset? ReopenedAt { get; set; }

    public string? ReopenReason { get; set; }

    public Guid? ReopenedByStaffId { get; set; }

    public string? ReopenedByName { get; set; }

    /// <summary>When Staff last moved it to another, free Table; its phones went with it.</summary>
    public DateTimeOffset? MovedAt { get; set; }

    /// <summary>Its Bill was paid, then reopened, and isn't settled again yet.</summary>
    public bool IsReopened => BillNumber is not null && PaidAt is null;

    /// <summary>Its Bill can still change and take Payments: it is open, or it was reopened.</summary>
    public bool IsUnpaid => ClosedAt is null || IsReopened;
}
