using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>
/// An Order's whole Bill as it stands: its <see cref="Billing.Bill"/>, under the rules it was paid with once it was
/// paid (reopened or not), else the Restaurant's rules now, less its Discount; and the Payments that count toward it,
/// in the order they were taken.
/// </summary>
public sealed record OrderBill(Bill Bill, IReadOnlyList<Payment> Payments)
{
    /// <summary>Above this total, in poisha (Tk 25,000), a Bill needs the buyer's name and BIN.</summary>
    public const long BuyerRequiredAbovePoisha = 2_500_000;

    /// <summary>What the Payments that count come to.</summary>
    public long PaidPoisha => Payments.Sum(p => p.AmountPoisha);

    /// <summary>What is still to pay: the total less what was paid.</summary>
    public long OwedPoisha => Bill.TotalPoisha - PaidPoisha;

    /// <summary>The Bill is over Tk 25,000: the buyer's name and BIN are required to settle it.</summary>
    public bool BuyerRequired => Bill.TotalPoisha > BuyerRequiredAbovePoisha;

    /// <summary>The same Bill, its lines and rules as they are, with <paramref name="discount"/> instead of its own.</summary>
    public OrderBill With(BillDiscount discount) => this with { Bill = Bill.OfLines(Bill.Lines, Bill.Rules, discount) };
}

/// <summary>
/// How the Billing module reads Orders' Bills, the one home of which Rounds and which Payments they count; and locks
/// an Order whose Bill can still change.
/// </summary>
public static class OrderBills
{
    /// <summary>
    /// The Order's Bill; with no Order (a Table with none open), an empty one under the Restaurant's rules now.
    /// </summary>
    public static async Task<OrderBill> BillOf(this KhaidaiDb db, Order? order) =>
        order is null
            ? new OrderBill(Bill.Of([], BillRules.Of(await RestaurantOf(db))), [])
            : (await db.BillsOf([order]))[order.Id];

    /// <summary>The Bills of these Orders, by Order id, read together in a few queries however many there are.</summary>
    public static async Task<IReadOnlyDictionary<Guid, OrderBill>> BillsOf(
        this KhaidaiDb db,
        IReadOnlyCollection<Order> orders)
    {
        var ids = orders.Select(o => o.Id).ToList();

        var rounds = (await db.Rounds
                .Include(r => r.Lines).ThenInclude(l => l.Options)
                .AsSplitQuery()
                .AsNoTracking()
                .Where(r => ids.Contains(r.OrderId))
                .OrderBy(r => r.SentAt)
                .ToListAsync())
            .ToLookup(r => r.OrderId);

        var payments = (await db.Payments
                .AsNoTracking()
                .Where(p => ids.Contains(p.OrderId))
                .ThatCount()
                .OrderBy(p => p.PaidAt)
                .ThenBy(p => p.Id)
                .ToListAsync())
            .ToLookup(p => p.OrderId);

        // Only an Order not yet paid takes the Restaurant's rules now.
        var rulesNow = orders.Any(o => FrozenRulesOf(o) is null) ? BillRules.Of(await RestaurantOf(db)) : null;

        return orders.ToDictionary(
            o => o.Id,
            o => new OrderBill(
                Bill.Of(rounds[o.Id], FrozenRulesOf(o) ?? rulesNow!, DiscountOf(o)),
                payments[o.Id].ToList()));
    }

    /// <summary>The Payments that count toward their Order's Bill: none set aside when the Bill was reopened.</summary>
    public static IQueryable<Payment> ThatCount(this IQueryable<Payment> payments) =>
        payments.Where(p => p.SetAsideAt == null);

    /// <summary>
    /// The Order whose Bill can still change, locked against Payments and Rounds until the transaction ends: an open
    /// Order behind its Table's row, which Payments and Rounds lock too; a reopened one behind its own. Null when the
    /// Restaurant has no such Order, or its Bill is paid or the Table was Cleared.
    /// </summary>
    public static async Task<Order?> LockUnpaidOrder(this KhaidaiDb db, Guid orderId)
    {
        var found = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId);
        if (found is null)
        {
            return null;
        }

        if (found.Status == OrderStatus.Open)
        {
            await db.Tables.Lock(t => t.Id, found.TableId);
        }

        var order = await db.Orders.LockSingleOrDefault(o => o.Id, orderId);

        // Moved to another Table before the lock: that Table's row isn't held, so a Payment there could slip past.
        var movedMeanwhile = order is { Status: OrderStatus.Open } && order.TableId != found.TableId;

        return order is { IsUnpaid: true } && !movedMeanwhile ? order : null;
    }

    /// <summary>The rules frozen when the Order's Bill was paid; null before that.</summary>
    private static BillRules? FrozenRulesOf(Order order) =>
        order.PaidVatPercent is { } vat
            ? new BillRules(vat, order.PaidPricesIncludeVat ?? false, order.PaidServiceChargePercent ?? 0)
            : null;

    /// <summary>The Order's Discount; null when it has none.</summary>
    private static BillDiscount? DiscountOf(Order order) =>
        order.DiscountReason is { } reason
            ? new BillDiscount(order.DiscountPercent, order.DiscountAmountPoisha, reason)
            : null;

    /// <summary>The Restaurant as this unit of work already holds it, such as locked to pay a Bill; else read.</summary>
    private static async Task<Restaurant> RestaurantOf(KhaidaiDb db) =>
        db.Restaurants.Local.SingleOrDefault(r => r.Id == db.RestaurantId)
        ?? await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId);
}
