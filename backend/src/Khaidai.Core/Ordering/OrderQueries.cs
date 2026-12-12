namespace Khaidai.Core.Ordering;

/// <summary>
/// An Order's statuses as EF Core queries them, translated to SQL: the one home of what "open" and "reopened" mean in
/// a query, matching <see cref="Order.Status"/>.
/// </summary>
public static class OrderQueries
{
    /// <summary>The Orders still open at their Tables: neither paid nor Cleared.</summary>
    public static IQueryable<Order> Open(this IQueryable<Order> orders) => orders.Where(o => o.ClosedAt == null);

    /// <summary>The Table's open Order, if it has one: a Table has at most one.</summary>
    public static IQueryable<Order> OpenAt(this IQueryable<Order> orders, Guid tableId) =>
        orders.Where(o => o.TableId == tableId && o.ClosedAt == null);

    /// <summary>The Orders whose paid Bill was reopened and isn't settled again yet.</summary>
    public static IQueryable<Order> Reopened(this IQueryable<Order> orders) =>
        orders.Where(o => o.BillNumber != null && o.PaidAt == null);
}
