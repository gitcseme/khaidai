using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>A Table whose open Order has asked for the Bill, as Waiters, Cashiers and Managers see it lit up.</summary>
public sealed record BillRequest(Guid TableId, string Table, DateTimeOffset BillRequestedAt);

/// <summary>
/// The Bill was asked for at <paramref name="Visit"/>; <paramref name="IsNew"/> unless a phone there had asked
/// already, when nothing changed.
/// </summary>
public sealed record BillAsked(Guid RestaurantId, TableVisit Visit, bool IsNew);

/// <summary>
/// "Ask for the Bill": any phone at the Table asks, and the Table lights up for Staff until the Order closes. The
/// unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class BillRequests(KhaidaiDb db, TableJoining joining, TimeProvider clock)
{
    private static readonly Refusal NothingToPay = Refusal.Conflict("There is nothing to pay yet: send a Round first.");

    /// <summary>Asks for the Bill of the Table's open Order; asking again keeps the first request.</summary>
    public async Task<Outcome<BillAsked>> Ask(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is null)
        {
            return TableJoining.NotJoined;
        }

        if (await db.Orders.SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null) is not { } order)
        {
            return NothingToPay;
        }

        var visit = new TableVisit(table.VisitId);
        if (order.BillRequestedAt is not null)
        {
            return new BillAsked(db.RestaurantId, visit, IsNew: false);
        }

        order.BillRequestedAt = clock.GetUtcNow();
        await db.SaveChangesAsync();

        return new BillAsked(db.RestaurantId, visit, IsNew: true);
    }

    /// <summary>Every Table whose open Order has asked for the Bill, the longest waiting first.</summary>
    public Task<List<BillRequest>> Open() =>
        (
            from order in db.Orders
            join table in db.Tables on order.TableId equals table.Id
            where order.ClosedAt == null && order.BillRequestedAt != null
            orderby order.BillRequestedAt
            select new BillRequest(table.Id, table.Label, order.BillRequestedAt!.Value))
        .ToListAsync();
}
