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

        var rules = BillRules.Of(await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId));
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null);
        if (order is null)
        {
            return new StaffBill(Bill.Of([], rules), false, [], 0, 0, false);
        }

        var bill = Bill.Of(await db.BilledRounds(order.Id), rules);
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
        if (!Enum.TryParse<PaymentMethod>(payment.Method, out var method) || !Enum.IsDefined(method))
        {
            return UnknownMethod;
        }

        if (payment.AmountPoisha <= 0)
        {
            return NoAmount;
        }

        var challan = Clean(payment.VatChallanNumber);
        var buyerName = Clean(payment.BuyerName);
        var buyerBin = Clean(payment.BuyerBin);
        if (challan?.Length > MaxVatChallanLength)
        {
            return LongChallan;
        }

        if (buyerName?.Length > MaxBuyerNameLength)
        {
            return LongBuyerName;
        }

        if (buyerBin is not null && !IsWellFormedBin(buyerBin))
        {
            return BadBin;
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
        var bill = Bill.Of(await db.BilledRounds(order.Id), BillRules.Of(restaurant));
        var owed = bill.TotalPoisha - (await db.PaymentsOf(order.Id)).Sum(p => p.AmountPoisha);
        if (owed <= 0)
        {
            return NothingOwed;
        }

        if (payment.AmountPoisha > owed)
        {
            return Refusal.Invalid($"Tk {Taka(owed)} is still owed; a Payment can't be more.");
        }

        order.VatChallanNumber = challan ?? order.VatChallanNumber;
        order.BuyerName = buyerName ?? order.BuyerName;
        order.BuyerBin = buyerBin ?? order.BuyerBin;

        var now = clock.GetUtcNow();
        var settles = payment.AmountPoisha == owed;
        if (settles && bill.TotalPoisha > BuyerRequiredAbovePoisha && (order.BuyerName is null || order.BuyerBin is null))
        {
            return NoBuyer;
        }

        db.Add(new Payment
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = order.RestaurantId,
            OrderId = order.Id,
            Method = method,
            AmountPoisha = payment.AmountPoisha,
            PaidAt = now,
            StaffMemberId = by.StaffMemberId,
            StaffName = by.Name,
        });

        var closedVisit = new TableVisit(table.VisitId);
        if (settles)
        {
            PayBill(order, restaurant, now);
            FreeTable(table);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new PaymentRecorded(
            db.RestaurantId,
            owed - payment.AmountPoisha,
            order.BillNumber,
            settles ? table.Code : null,
            closedVisit);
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

    /// <summary>The Table starts a new visit with a new Table Code: the last visit's phones no longer order to it.</summary>
    private static void FreeTable(Table table)
    {
        var code = table.Code;
        while (table.Code == code)
        {
            table.Code = Table.NewCode();
        }

        table.VisitId = Guid.CreateVersion7();
    }

    private Task<Table?> TableInUse(Guid tableId) =>
        db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string Taka(long poisha) =>
        (poisha / 100m).ToString(poisha % 100 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);
}
