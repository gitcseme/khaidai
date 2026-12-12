using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>Where an Order stands in its lifecycle.</summary>
public enum OrderStatus
{
    /// <summary>Still open at its Table: Rounds land on it, and its Bill can still change and take Payments.</summary>
    Open,

    /// <summary>Its Bill was paid: the Order closed then, with a Bill number.</summary>
    Paid,

    /// <summary>A Manager Cleared the Table: closed without payment and without a Bill number.</summary>
    Cleared,

    /// <summary>Its paid Bill was reopened and isn't settled again yet; it keeps its number, the Table stays free.</summary>
    Reopened,
}

/// <summary>
/// A Table's whole visit: opened by its first Round, closed when its Bill is paid or the Table is cleared. It owns its
/// lifecycle: Staff and Guests change it only through its methods, each of which keeps its rules.
/// </summary>
public sealed class Order : Entity, IRestaurantOwned
{
    /// <summary>The longest reason a Staff member may give for a correction, such as a Discount or Clear Table.</summary>
    public const int MaxReasonLength = 200;

    public const int MaxVatChallanLength = 40;

    public const int MaxBuyerNameLength = 100;

    /// <summary>A VAT Business Identification Number is 9 or 13 digits.</summary>
    public const int MaxBinLength = 13;

    private static readonly Refusal NoReason = Refusal.Invalid("Give a reason.");

    private static readonly Refusal LongReason = Refusal.Invalid($"A reason has at most {MaxReasonLength} characters.");

    private static readonly Refusal OnlyPaidReopens = Refusal.Conflict("Only a paid Bill can be reopened.");

    public Guid RestaurantId { get; private set; }

    public Guid TableId { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// When it was flagged as an Idle Order: open with no new Round for longer than the idle limit. A new Round
    /// clears the flag; nothing closes the Order by itself.
    /// </summary>
    public DateTimeOffset? FlaggedIdleAt { get; private set; }

    /// <summary>
    /// When a phone at the Table first asked for the Bill: the Table lights up for Waiters, Cashiers and Managers,
    /// and every phone shows that Staff are coming. Rounds can still be sent until the Bill is paid.
    /// </summary>
    public DateTimeOffset? BillRequestedAt { get; private set; }

    /// <summary>The Table's visit it was opened on: the phones that joined that visit keep its paid Bill.</summary>
    public Guid VisitId { get; private set; }

    /// <summary>When its Payments reached the Bill's total: the Order closed then.</summary>
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>The paid Bill's gapless serial number within the Restaurant; none until paid, and never on Clear Table.</summary>
    public int? BillNumber { get; private set; }

    /// <summary>
    /// The Restaurant's VAT rate, "prices include VAT", service charge and BIN as they were when it was paid, so
    /// later changes to Settings never change a paid Bill.
    /// </summary>
    public int? PaidVatPercent { get; private set; }

    public bool? PaidPricesIncludeVat { get; private set; }

    public int? PaidServiceChargePercent { get; private set; }

    public string? PaidRestaurantBin { get; private set; }

    /// <summary>The number of the official VAT challan issued for this Bill, as the Cashier noted it.</summary>
    public string? VatChallanNumber { get; private set; }

    /// <summary>The buyer's name, required with their BIN on a Bill over Tk 25,000.</summary>
    public string? BuyerName { get; private set; }

    public string? BuyerBin { get; private set; }

    /// <summary>
    /// The Discount a Manager applied to the whole Bill: a percentage, or a fixed amount, never both; with its
    /// reason, and who applied it.
    /// </summary>
    public int? DiscountPercent { get; private set; }

    public long? DiscountAmountPoisha { get; private set; }

    public string? DiscountReason { get; private set; }

    public Guid? DiscountedByStaffId { get; private set; }

    public string? DiscountedByName { get; private set; }

    /// <summary>
    /// When a Manager Cleared the Table: the Order closed without payment and without a Bill number, for a reason,
    /// such as a walk-out or a test Order.
    /// </summary>
    public DateTimeOffset? ClearedAt { get; private set; }

    public string? ClearReason { get; private set; }

    public Guid? ClearedByStaffId { get; private set; }

    public string? ClearedByName { get; private set; }

    /// <summary>
    /// When a Manager last reopened its paid Bill, for a reason: it keeps its number, its Payments no longer count,
    /// and it is settled again at the counter. The Table stays free meanwhile.
    /// </summary>
    public DateTimeOffset? ReopenedAt { get; private set; }

    public string? ReopenReason { get; private set; }

    public Guid? ReopenedByStaffId { get; private set; }

    public string? ReopenedByName { get; private set; }

    /// <summary>When Staff last moved it to another, free Table; its phones went with it.</summary>
    public DateTimeOffset? MovedAt { get; private set; }

    /// <summary>Where it stands: open, paid, Cleared, or reopened.</summary>
    public OrderStatus Status =>
        ClosedAt is null ? OrderStatus.Open
        : ClearedAt is not null ? OrderStatus.Cleared
        : PaidAt is null ? OrderStatus.Reopened
        : OrderStatus.Paid;

    /// <summary>Its Bill was paid, then reopened, and isn't settled again yet.</summary>
    public bool IsReopened => Status == OrderStatus.Reopened;

    /// <summary>Its Bill can still change and take Payments: it is open, or it was reopened.</summary>
    public bool IsUnpaid => Status is OrderStatus.Open or OrderStatus.Reopened;

    /// <summary>A new Order at the Table, on its visit <paramref name="visitId"/>, opened by its first Round.</summary>
    public static Order OpenAt(Table table, Guid visitId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = table.RestaurantId,
            TableId = table.Id,
            VisitId = visitId,
            OpenedAt = now,
        };

    /// <summary>Why a reason a Staff member gave won't do; null when it will.</summary>
    public static Refusal? WhyNotReason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? NoReason
        : reason.Trim().Length > MaxReasonLength ? LongReason
        : null;

    /// <summary>The Table has ordered again: the Order is no longer Idle, and the idle limit counts from now.</summary>
    public void TookRound() => FlaggedIdleAt = null;

    /// <summary>Flags it as an Idle Order.</summary>
    public void FlagIdle(DateTimeOffset now) => FlaggedIdleAt = now;

    /// <summary>A phone at the Table asks for the Bill; false when one had asked already, which keeps the first time.</summary>
    public bool AskForBill(DateTimeOffset now)
    {
        if (BillRequestedAt is not null)
        {
            return false;
        }

        BillRequestedAt = now;
        return true;
    }

    /// <summary>Moves it to another Table, which takes over its visit.</summary>
    public void MoveTo(Table table, DateTimeOffset now)
    {
        RequireStatus(OrderStatus.Open);
        TableId = table.Id;
        MovedAt = now;
    }

    /// <summary>
    /// Applies a Discount to the whole Bill, replacing any it had: a percentage or a fixed amount, with its reason,
    /// recorded against the Manager who applied it.
    /// </summary>
    public void Discount(int? percent, long? amountPoisha, string reason, StaffHand by)
    {
        RequireUnpaid();
        DiscountPercent = percent;
        DiscountAmountPoisha = amountPoisha;
        DiscountReason = reason.Trim();
        DiscountedByStaffId = by.StaffMemberId;
        DiscountedByName = by.Name;
    }

    /// <summary>
    /// Notes the VAT challan number and the buyer, as the Cashier entered them with a Payment; any not given keeps
    /// what was noted before.
    /// </summary>
    public void NoteBillDetails(string? vatChallanNumber, string? buyerName, string? buyerBin)
    {
        RequireUnpaid();
        VatChallanNumber = vatChallanNumber ?? VatChallanNumber;
        BuyerName = buyerName ?? BuyerName;
        BuyerBin = buyerBin ?? BuyerBin;
    }

    /// <summary>
    /// Its Payments reached the Bill's total: it takes Bill number <paramref name="billNumber"/>, keeps the
    /// Restaurant's rules as they are now, and closes.
    /// </summary>
    public void Pay(int billNumber, Restaurant restaurant, DateTimeOffset now)
    {
        RequireStatus(OrderStatus.Open);
        BillNumber = billNumber;
        PaidAt = now;
        ClosedAt = now;
        PaidVatPercent = restaurant.VatPercent;
        PaidPricesIncludeVat = restaurant.PricesIncludeVat;
        PaidServiceChargePercent = restaurant.ServiceChargePercent;
        PaidRestaurantBin = restaurant.Bin;
    }

    /// <summary>
    /// Its reopened Bill is settled again: it keeps the date and time it was first paid, as it keeps its number and
    /// rules; it closed then.
    /// </summary>
    public void SettleAgain()
    {
        RequireStatus(OrderStatus.Reopened);
        PaidAt = ClosedAt;
    }

    /// <summary>
    /// Clear Table: closes it without payment and without a Bill number, for a reason, recorded against the Manager.
    /// </summary>
    public void Clear(string reason, StaffHand by, DateTimeOffset now)
    {
        RequireStatus(OrderStatus.Open);
        ClosedAt = now;
        ClearedAt = now;
        ClearReason = reason.Trim();
        ClearedByStaffId = by.StaffMemberId;
        ClearedByName = by.Name;
    }

    /// <summary>
    /// Reopens its paid Bill, for a reason, recorded against the Manager: it is no longer paid, but keeps its number,
    /// the rules it was paid with and when it closed. Refused unless its Bill is paid.
    /// </summary>
    public Refusal? Reopen(string reason, StaffHand by, DateTimeOffset now)
    {
        if (Status != OrderStatus.Paid)
        {
            return IsReopened ? Refusal.Conflict($"Bill No. {BillNumber} is reopened already.") : OnlyPaidReopens;
        }

        PaidAt = null;
        ReopenedAt = now;
        ReopenReason = reason.Trim();
        ReopenedByStaffId = by.StaffMemberId;
        ReopenedByName = by.Name;
        return null;
    }

    private void RequireUnpaid()
    {
        if (!IsUnpaid)
        {
            throw new InvalidOperationException($"Order {Id} is {Status}: its Bill can't change.");
        }
    }

    private void RequireStatus(OrderStatus status)
    {
        if (Status != status)
        {
            throw new InvalidOperationException($"Order {Id} is {Status}, not {status}.");
        }
    }
}
