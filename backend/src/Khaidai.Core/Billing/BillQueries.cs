using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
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

    /// <summary>The Payments taken toward the Order's Bill, in the order they were taken.</summary>
    public static Task<List<Payment>> PaymentsOf(this KhaidaiDb db, Guid orderId) =>
        db.Payments
            .AsNoTracking()
            .Where(p => p.OrderId == orderId)
            .OrderBy(p => p.PaidAt)
            .ThenBy(p => p.Id)
            .ToListAsync();
}
