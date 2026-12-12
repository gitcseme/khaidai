using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>What the Billing module reads of an Order: the Rounds its Bill counts, and the Payments toward it.</summary>
public static class BillQueries
{
    /// <summary>Every Round of the Order with its lines and their Options, oldest first, as the Bill counts them.</summary>
    public static Task<List<Round>> BilledRounds(this KhaidaiDb db, Guid orderId) =>
        db.Rounds
            .Include(r => r.Lines).ThenInclude(l => l.Options)
            .AsSplitQuery()
            .AsNoTracking()
            .Where(r => r.OrderId == orderId)
            .OrderBy(r => r.SentAt)
            .ToListAsync();

    /// <summary>
    /// The Payments that count toward the Order's Bill, in the order they were taken: none set aside when the Bill
    /// was reopened.
    /// </summary>
    public static Task<List<Payment>> PaymentsOf(this KhaidaiDb db, Guid orderId) =>
        db.Payments
            .AsNoTracking()
            .Where(p => p.OrderId == orderId && p.SetAsideAt == null)
            .OrderBy(p => p.PaidAt)
            .ThenBy(p => p.Id)
            .ToListAsync();

    /// <summary>
    /// The Order's Bill: under the rules it was paid with, once it was paid (reopened or not), else the
    /// Restaurant's rules now; less its Discount.
    /// </summary>
    public static async Task<Bill> BillOf(this KhaidaiDb db, Order order, Restaurant restaurant) =>
        Bill.Of(await db.BilledRounds(order.Id), RulesOf(order, restaurant), BillDiscount.Of(order));

    /// <summary>The rules frozen when the Order's Bill was paid, or the Restaurant's rules now before that.</summary>
    public static BillRules RulesOf(Order order, Restaurant restaurant) =>
        order.PaidVatPercent is { } vat
            ? new BillRules(vat, order.PaidPricesIncludeVat ?? false, order.PaidServiceChargePercent ?? 0)
            : BillRules.Of(restaurant);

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
}
