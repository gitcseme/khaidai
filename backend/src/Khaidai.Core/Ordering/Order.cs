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
}
