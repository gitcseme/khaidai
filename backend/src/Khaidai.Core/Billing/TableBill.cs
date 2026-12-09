using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>The Bill as every phone at the Table sees it, and whether someone there has asked for it.</summary>
public sealed record TableBillView(Bill Bill, bool BillRequested);

/// <summary>
/// The Bill of a Table's open Order, which only phones that entered the Table Code see. The unit of work is scoped
/// to the Table's Restaurant already.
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
        var rounds = order is null
            ? []
            : await db.Rounds
                .Include(r => r.Lines).ThenInclude(l => l.Options)
                .AsSplitQuery()
                .Where(r => r.OrderId == order.Id)
                .OrderBy(r => r.SentAt)
                .ToListAsync();

        return new TableBillView(Bill.Of(rounds, BillRules.Of(restaurant)), order?.BillRequestedAt is not null);
    }
}
