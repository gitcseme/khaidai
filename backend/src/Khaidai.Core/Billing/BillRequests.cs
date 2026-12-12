using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>A Table whose open Order has asked for the Bill, as Waiters, Cashiers and Managers see it lit up.</summary>
public sealed record BillRequest(Guid TableId, string Table, DateTimeOffset BillRequestedAt);

/// <summary>
/// The Bill was asked for at the Table's <paramref name="Visit"/>, for the first time; never when a phone there had
/// asked already, and nothing changed.
/// </summary>
public sealed record BillAsked(Guid RestaurantId, TableVisit Visit) : Happening;

/// <summary>
/// "Ask for the Bill": any phone at the Table asks, and the Table lights up for Staff until the Order closes. The
/// unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class BillRequests(KhaidaiDb db, IHappenings happenings, TimeProvider clock)
{
    private static readonly Refusal NothingToPay = Refusal.Conflict("There is nothing to pay yet: send a Round first.");

    /// <summary>
    /// The seated phone asks for the Bill of its Table's open Order; asking again keeps the first request.
    /// </summary>
    public async Task<Outcome<Saved>> Ask(SeatedPhone seated)
    {
        if (await db.Orders.OpenAt(seated.Table.Id).SingleOrDefaultAsync() is not { } order)
        {
            return NothingToPay;
        }

        if (!order.AskForBill(clock.GetUtcNow()))
        {
            return Saved.Now;
        }

        await db.SaveChangesAsync();
        await happenings.Tell(new BillAsked(db.RestaurantId, seated.Visit));

        return Saved.Now;
    }

    /// <summary>Every Table whose open Order has asked for the Bill, the longest waiting first.</summary>
    public Task<List<BillRequest>> Open() =>
        (
            from order in db.Orders.Open()
            join table in db.Tables on order.TableId equals table.Id
            where order.BillRequestedAt != null
            orderby order.BillRequestedAt
            select new BillRequest(table.Id, table.Label, order.BillRequestedAt!.Value))
        .ToListAsync();
}
