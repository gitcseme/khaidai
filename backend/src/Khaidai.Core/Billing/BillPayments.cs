using System.Globalization;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>
/// A Payment as the Cashier enters it: cash or card, an amount, and, for the Bill, the VAT challan number and the
/// buyer's name and BIN when they are given.
/// </summary>
public sealed record PaymentToRecord(
    string Method,
    long AmountPoisha,
    string? VatChallanNumber,
    string? BuyerName,
    string? BuyerBin);

/// <summary>The open Order's Bill at the counter, with the Payments taken toward it so far.</summary>
/// <param name="BuyerRequired">The Bill is over Tk 25,000: the buyer's name and BIN are required to settle it.</param>
public sealed record StaffBill(
    Bill Bill,
    bool BillRequested,
    IReadOnlyList<Payment> Payments,
    long PaidPoisha,
    long OwedPoisha,
    bool BuyerRequired);

/// <summary>
/// A Payment was recorded. When it settled the Bill (<paramref name="BillNumber"/> set), the Order closed, and the
/// Table moved on to a new visit with <paramref name="NewTableCode"/>; <paramref name="ClosedVisit"/> is the visit
/// whose phones are told.
/// </summary>
public sealed record PaymentRecorded(
    Guid RestaurantId,
    long OwedPoisha,
    int? BillNumber,
    string? NewTableCode,
    TableVisit ClosedVisit)
{
    public bool Paid => BillNumber is not null;
}

/// <summary>
/// The Cashier settles a Table's Bill with one or more Payments. The Payment that brings them to the total pays the
/// Bill: inside the same transaction it takes the Restaurant's next gapless Bill number, closes the Order, and frees
/// the Table with a new Table Code, so every phone of the visit is unlinked. The unit of work is scoped to the
/// Restaurant already.
/// </summary>
public sealed class BillPayments(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>Above this total, in poisha (Tk 25,000), a Bill needs the buyer's name and BIN.</summary>
    public const long BuyerRequiredAbovePoisha = 2_500_000;

    public const int MaxVatChallanLength = 40;

    public const int MaxBuyerNameLength = 100;

    private static readonly Refusal UnknownMethod = Refusal.Invalid("A Payment is cash or card.");

    private static readonly Refusal NoAmount = Refusal.Invalid("A Payment needs an amount.");

    private static readonly Refusal BadBin = Refusal.Invalid("A BIN is 9 or 13 digits.");

    private static readonly Refusal LongChallan =
        Refusal.Invalid($"A VAT challan number has at most {MaxVatChallanLength} characters.");

    private static readonly Refusal LongBuyerName =
        Refusal.Invalid($"A buyer's name has at most {MaxBuyerNameLength} characters.");

    private static readonly Refusal NoBuyer = Refusal.Invalid("A Bill over Tk 25,000 needs the buyer's name and BIN.");

    private static readonly Refusal NothingOwed = Refusal.Conflict("This Bill comes to nothing: there is nothing to pay.");

    /// <summary>Whether <paramref name="bin"/> is a well-formed VAT Business Identification Number: 9 or 13 digits.</summary>
    public static bool IsWellFormedBin(string bin) => bin.Length is 9 or 13 && bin.All(char.IsAsciiDigit);

    /// <summary>The Bill of the Table's open Order and what was paid toward it; an empty one with no Order open.</summary>
    public async Task<Outcome<StaffBill>> View(Guid tableId)
    {
        if (await TableInUse(tableId) is not { } table)
        {
            return Refusal.NotFound();
        }

        var restaurant = await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId);
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null);

        return order is null
            ? new StaffBill(Bill.Of([], BillRules.Of(restaurant)), false, [], 0, 0, false)
            : await StaffBillOf(order, restaurant);
    }

    /// <summary>
    /// The Bill of any Order of the Restaurant, such as a reopened one, and what counts as paid toward it; not found
    /// when the Restaurant has no such Order.
    /// </summary>
    public async Task<Outcome<StaffBill>> ViewOrder(Guid orderId)
    {
        if (await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId) is not { } order)
        {
            return Refusal.NotFound();
        }

        var restaurant = await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId);

        return await StaffBillOf(order, restaurant);
    }

    private async Task<StaffBill> StaffBillOf(Order order, Restaurant restaurant)
    {
        var bill = await db.BillOf(order, restaurant);
        var payments = await db.PaymentsOf(order.Id);
        var paid = payments.Sum(p => p.AmountPoisha);

        return new StaffBill(
            bill,
            order.BillRequestedAt is not null,
            payments,
            paid,
            bill.TotalPoisha - paid,
            bill.TotalPoisha > BuyerRequiredAbovePoisha);
    }

    /// <summary>
    /// Records a Payment toward the Bill of the Table's open Order; one that reaches the total pays the Bill. A
    /// Payment is never more than what is still owed.
    /// </summary>
    public async Task<Outcome<PaymentRecorded>> Pay(Guid tableId, PaymentToRecord payment, StaffHand by)
    {
        if (WhyNot(payment) is { } whyNot)
        {
            return whyNot;
        }

        // Payments at one Table are taken one after another, and Rounds sent to it wait for them (see RoundSender);
        // the Restaurant's Bill numbers too. The Table's row, then the counter's, stay locked until this Payment is
        // committed.
        await using var transaction = await db.Database.BeginTransactionAsync();

        if (await db.Tables.LockSingleOrDefault(t => t.Id, tableId) is not { DeletedAt: null } table)
        {
            return Refusal.NotFound();
        }

        if (await db.Orders.SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null) is not { } order)
        {
            return Refusal.Conflict($"Table {table.Label} has no open Order to pay.");
        }

        var restaurant = (await db.Restaurants.LockSingleOrDefault(r => r.Id, db.RestaurantId))!;
        var owed = await Take(order, restaurant, payment, by);
        if (owed.Refusal is { } refusal)
        {
            return refusal;
        }

        var closedVisit = new TableVisit(table.VisitId);
        var settles = owed.LeftPoisha == 0;
        if (settles)
        {
            PayBill(order, restaurant, clock.GetUtcNow());
            table.StartNewVisit();
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new PaymentRecorded(
            db.RestaurantId,
            owed.LeftPoisha,
            order.BillNumber,
            settles ? table.Code : null,
            closedVisit);
    }

    /// <summary>
    /// Records a Payment toward the Bill of the Order with this id: an open Order's at its Table, as
    /// <see cref="Pay"/> does; or a reopened Bill's, which settles it again under the number it kept.
    /// </summary>
    public async Task<Outcome<PaymentRecorded>> PayOrder(Guid orderId, PaymentToRecord payment, StaffHand by)
    {
        if (WhyNot(payment) is { } whyNot)
        {
            return whyNot;
        }

        var tableOfOpenOrder = await db.Orders
            .Where(o => o.Id == orderId && o.ClosedAt == null)
            .Select(o => (Guid?)o.TableId)
            .SingleOrDefaultAsync();
        if (tableOfOpenOrder is { } tableId)
        {
            return await Pay(tableId, payment, by);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.LockUnpaidOrder(orderId) is not { IsReopened: true } order)
        {
            return Refusal.NotFound();
        }

        var restaurant = await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId);
        var owed = await Take(order, restaurant, payment, by);
        if (owed.Refusal is { } refusal)
        {
            return refusal;
        }

        // Settled again, it keeps the date and time it was first paid, as it keeps its number: it closed then.
        if (owed.LeftPoisha == 0)
        {
            order.PaidAt = order.ClosedAt;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new PaymentRecorded(
            db.RestaurantId,
            owed.LeftPoisha,
            order.BillNumber,
            NewTableCode: null,
            new TableVisit(order.VisitId));
    }

    /// <summary>What is left to pay after a Payment, or why it can't be taken.</summary>
    private sealed record Owed(long LeftPoisha, Refusal? Refusal);

    /// <summary>
    /// Adds the Payment toward the Order's Bill, not yet saved, unless it is more than is owed, or it settles a Bill
    /// over Tk 25,000 without the buyer.
    /// </summary>
    private async Task<Owed> Take(Order order, Restaurant restaurant, PaymentToRecord payment, StaffHand by)
    {
        var bill = await db.BillOf(order, restaurant);
        var owed = bill.TotalPoisha - (await db.PaymentsOf(order.Id)).Sum(p => p.AmountPoisha);
        if (owed <= 0)
        {
            return new Owed(owed, NothingOwed);
        }

        if (payment.AmountPoisha > owed)
        {
            return new Owed(owed, Refusal.Invalid($"Tk {Taka(owed)} is still owed; a Payment can't be more."));
        }

        order.VatChallanNumber = Clean(payment.VatChallanNumber) ?? order.VatChallanNumber;
        order.BuyerName = Clean(payment.BuyerName) ?? order.BuyerName;
        order.BuyerBin = Clean(payment.BuyerBin) ?? order.BuyerBin;

        var settles = payment.AmountPoisha == owed;
        if (settles && bill.TotalPoisha > BuyerRequiredAbovePoisha && (order.BuyerName is null || order.BuyerBin is null))
        {
            return new Owed(owed, NoBuyer);
        }

        db.Add(new Payment
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = order.RestaurantId,
            OrderId = order.Id,
            Method = Enum.Parse<PaymentMethod>(payment.Method),
            AmountPoisha = payment.AmountPoisha,
            PaidAt = clock.GetUtcNow(),
            StaffMemberId = by.StaffMemberId,
            StaffName = by.Name,
        });

        return new Owed(owed - payment.AmountPoisha, null);
    }

    /// <summary>Why the Payment, as entered, can't be taken toward any Bill; null when it can.</summary>
    private static Refusal? WhyNot(PaymentToRecord payment)
    {
        if (!Enum.TryParse<PaymentMethod>(payment.Method, out var method) || !Enum.IsDefined(method))
        {
            return UnknownMethod;
        }

        if (payment.AmountPoisha <= 0)
        {
            return NoAmount;
        }

        var challan = Clean(payment.VatChallanNumber);
        var buyerBin = Clean(payment.BuyerBin);

        return challan?.Length > MaxVatChallanLength ? LongChallan
            : Clean(payment.BuyerName)?.Length > MaxBuyerNameLength ? LongBuyerName
            : buyerBin is not null && !IsWellFormedBin(buyerBin) ? BadBin
            : null;
    }

    /// <summary>Gives the Bill the Restaurant's next number, keeps its rules as they are now, and closes the Order.</summary>
    private static void PayBill(Order order, Restaurant restaurant, DateTimeOffset now)
    {
        restaurant.LastBillNumber++;
        order.BillNumber = restaurant.LastBillNumber;
        order.PaidAt = now;
        order.ClosedAt = now;
        order.PaidVatPercent = restaurant.VatPercent;
        order.PaidPricesIncludeVat = restaurant.PricesIncludeVat;
        order.PaidServiceChargePercent = restaurant.ServiceChargePercent;
        order.PaidRestaurantBin = restaurant.Bin;
    }

    private Task<Table?> TableInUse(Guid tableId) =>
        db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string Taka(long poisha) =>
        (poisha / 100m).ToString(poisha % 100 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);
}
