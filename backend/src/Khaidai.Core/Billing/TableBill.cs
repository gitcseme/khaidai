using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>The Bill as every phone at the Table sees it, and whether someone there has asked for it.</summary>
public sealed record TableBillView(Bill Bill, bool BillRequested);

/// <summary>
/// A paid Bill as the phones of its visit keep it: its number and when it was paid, the Restaurant that issued it, the
/// Order's VAT challan number and buyer, the Bill under the rules it was paid with, and the Payments that settled it.
/// </summary>
public sealed record PaidBillView(Order Order, Restaurant Restaurant, Bill Bill, IReadOnlyList<Payment> Payments);

/// <summary>
/// The Bill of a Table's open Order, which only phones that entered the Table Code see; and, once it is paid, the
/// paid Bill, which the phones of that visit still see. The unit of work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class TableBill(KhaidaiDb db, TableJoining joining)
{
    /// <summary>The Bill so far; with no Order open yet, an empty one.</summary>
    public async Task<Outcome<TableBillView>> View(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is null)
        {
            return TableJoining.NotJoined;
        }

        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var order = await db.Orders.SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null);
        var rounds = order is null ? [] : await db.BilledRounds(order.Id);

        return new TableBillView(Bill.Of(rounds, BillRules.Of(restaurant)), order?.BillRequestedAt is not null);
    }

    /// <summary>
    /// The paid Bill of the visit this phone last joined at the Table; not found while that visit's Order is open, or
    /// if the phone never joined. A phone that joins the Table's next visit sees that visit instead.
    /// </summary>
    public async Task<Outcome<PaidBillView>> Paid(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        var visitId = await db.JoinedPhones
            .Where(p => p.TableId == table.Id && p.DeviceToken == deviceToken)
            .OrderByDescending(p => p.JoinedAt)
            .ThenByDescending(p => p.Id)
            .Select(p => (Guid?)p.VisitId)
            .FirstOrDefaultAsync();

        var order = visitId is null
            ? null
            : await db.Orders.SingleOrDefaultAsync(o =>
                o.TableId == table.Id && o.VisitId == visitId && o.BillNumber != null);
        if (order is null)
        {
            return Refusal.NotFound();
        }

        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var rules = new BillRules(
            order.PaidVatPercent ?? 0,
            order.PaidPricesIncludeVat ?? false,
            order.PaidServiceChargePercent ?? 0);
        var payments = await db.PaymentsOf(order.Id);

        return new PaidBillView(order, restaurant, Bill.Of(await db.BilledRounds(order.Id), rules), payments);
    }
}

