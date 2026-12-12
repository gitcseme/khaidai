using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>Where an Order stands on the Orders list.</summary>
public enum OrderRowStatus
{
    /// <summary>Its Bill was paid: it counts toward the list's count and sum.</summary>
    Paid,

    /// <summary>Still open at its Table, with its running total.</summary>
    InProgress,

    /// <summary>A Manager Cleared the Table: closed without payment, "Cleared, not paid".</summary>
    Cleared,

    /// <summary>Its paid Bill was reopened and isn't settled again yet.</summary>
    Reopened,
}

/// <summary>One Order on the list.</summary>
/// <param name="CompletedAt">When its Bill was paid, or the Table Cleared; null while in progress.</param>
/// <param name="PaymentMethods">The methods its Payments used, each once, in the order they were first taken.</param>
public sealed record OrderRow(
    Guid OrderId,
    OrderRowStatus Status,
    DateTimeOffset? CompletedAt,
    string Table,
    int? BillNumber,
    long TotalPoisha,
    IReadOnlyList<PaymentMethod> PaymentMethods);

/// <summary>
/// The Orders of the calendar days from <paramref name="From"/> to <paramref name="To"/>: <paramref name="Count"/>
/// paid Orders, whose totals sum to <paramref name="TotalPoisha"/>.
/// </summary>
public sealed record OrdersOfDays(DateOnly From, DateOnly To, int Count, long TotalPoisha, IReadOnlyList<OrderRow> Orders);

/// <summary>
/// The Orders list: the Orders completed on each calendar day, Bangladesh time, midnight to midnight; the business-day
/// cut-off plays no part. A paid Order counts on the day its Bill was first paid, a Cleared one on the day it was
/// Cleared. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class OrdersList(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>The longest range the list covers at once, in days.</summary>
    public const int MaxDays = 366;

    private static readonly Refusal TodayOnly = Refusal.NotAllowed("Managers see today's Orders; Owners any day.");

    private static readonly Refusal Backwards = Refusal.Invalid("A range ends on or after the day it starts.");

    private static readonly Refusal TooLong = Refusal.Invalid($"A range covers at most {MaxDays} days.");

    /// <summary>
    /// The Orders of the days from <paramref name="from"/> to <paramref name="to"/>, or of today when both are null,
    /// for a Staff member holding <paramref name="roles"/>: an Owner may ask for any days, anyone else for today only.
    /// </summary>
    public async Task<Outcome<OrdersOfDays>> Of(DateOnly? from, DateOnly? to, StaffRoles roles)
    {
        var today = Restaurant.LocalDay(clock.GetUtcNow());
        var first = from ?? to ?? today;
        var last = to ?? from ?? today;

        if (!roles.HasFlag(StaffRoles.Owner) && (first, last) != (today, today))
        {
            return TodayOnly;
        }

        if (last < first)
        {
            return Backwards;
        }

        if (last.DayNumber - first.DayNumber + 1 > MaxDays)
        {
            return TooLong;
        }

        var start = Restaurant.LocalDayStart(first);
        var end = Restaurant.LocalDayStart(last.AddDays(1));

        var takesInToday = first <= today && today <= last;

        // A reopened Bill closed when it was first paid, and keeps that moment when it is settled again.
        var orders = await db.Orders.AsNoTracking()
            .Where(o => (o.ClosedAt >= start && o.ClosedAt < end) || (takesInToday && o.ClosedAt == null))
            .OrderByDescending(o => o.OpenedAt)
            .ToListAsync();

        var rows = (await RowsOf(orders))
            .OrderBy(r => r.Status == OrderRowStatus.InProgress ? 0 : 1)
            .ThenByDescending(r => r.CompletedAt)
            .ToList();
        var counted = rows.Where(r => r.Status == OrderRowStatus.Paid).ToList();

        return new OrdersOfDays(first, last, counted.Count, counted.Sum(r => r.TotalPoisha), rows);
    }

    private async Task<List<OrderRow>> RowsOf(IReadOnlyList<Order> orders)
    {
        var bills = await db.BillsOf(orders);
        var tableIds = orders.Select(o => o.TableId).Distinct().ToList();
        var tables = await db.Tables.AsNoTracking()
            .Where(t => tableIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Label);

        return orders
            .Select(o => new OrderRow(
                o.Id,
                StatusOf(o),
                o.ClosedAt,
                tables[o.TableId],
                o.BillNumber,
                bills[o.Id].Bill.TotalPoisha,
                bills[o.Id].Payments.Select(p => p.Method).Distinct().ToList()))
            .ToList();
    }

    private static OrderRowStatus StatusOf(Order order) =>
        order.Status switch
        {
            OrderStatus.Open => OrderRowStatus.InProgress,
            OrderStatus.Cleared => OrderRowStatus.Cleared,
            OrderStatus.Reopened => OrderRowStatus.Reopened,
            _ => OrderRowStatus.Paid,
        };

}
