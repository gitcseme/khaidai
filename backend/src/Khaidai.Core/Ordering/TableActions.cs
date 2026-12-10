using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A Table's Order closed without payment; <paramref name="ClosedVisit"/> is the visit whose phones are told.
/// </summary>
public sealed record TableCleared(Guid RestaurantId, TableVisit ClosedVisit);

/// <summary>An Order moved to another Table; <paramref name="Visit"/>, its visit, moved with it.</summary>
public sealed record OrderMoved(Guid RestaurantId, TableVisit Visit);

/// <summary>
/// Staff handle a Table's awkward cases: a Manager Clears it or gives it a new Table Code; a Cashier or Manager
/// moves its Order to a free Table or removes a stranger's phone. Each is recorded against who did it. The unit of
/// work is scoped to the Restaurant already.
/// </summary>
public sealed class TableActions(KhaidaiDb db, TimeProvider clock)
{
    public const int MaxReasonLength = 200;

    private static readonly Refusal NoReason = Refusal.Invalid("Give a reason.");

    private static readonly Refusal LongReason = Refusal.Invalid($"A reason has at most {MaxReasonLength} characters.");

    /// <summary>
    /// Clear Table: closes the Table's open Order without payment and without a Bill number, for a reason, and the
    /// Table starts a new visit with a new Table Code, so the visit's phones are no longer linked to it.
    /// </summary>
    public async Task<Outcome<TableCleared>> Clear(Guid tableId, string? reason, StaffHand by)
    {
        if (WhyNot(reason) is { } badReason)
        {
            return badReason;
        }

        // Payments and Rounds at the Table lock its row too: none lands on the Order as it closes.
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Tables.LockSingleOrDefault(t => t.Id, tableId) is not { DeletedAt: null } table)
        {
            return Refusal.NotFound();
        }

        if (await OpenOrderAt(table) is not { } order)
        {
            return Refusal.Conflict($"Table {table.Label} has no open Order to clear.");
        }

        var closedVisit = new TableVisit(table.VisitId);
        order.ClosedAt = clock.GetUtcNow();
        order.ClearedAt = order.ClosedAt;
        order.ClearReason = reason!.Trim();
        order.ClearedByStaffId = by.StaffMemberId;
        order.ClearedByName = by.Name;
        table.StartNewVisit();

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new TableCleared(db.RestaurantId, closedVisit);
    }

    /// <summary>
    /// A new Table Code mid-visit, when the code leaked: the old one stops joining, and the phones already joined
    /// stay joined to the visit.
    /// </summary>
    public async Task<Outcome<Table>> NewCode(Guid tableId)
    {
        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        table.ChangeCode();
        await db.SaveChangesAsync();

        return table;
    }

    /// <summary>
    /// Moves the Table's open Order to a free Table, when the group changes seats. The new Table takes over the
    /// visit, so its phones follow the Order there without the Table Code; the Table left behind starts a new visit
    /// with a new Table Code.
    /// </summary>
    public async Task<Outcome<OrderMoved>> Move(Guid tableId, Guid toTableId)
    {
        if (tableId == toTableId)
        {
            return Refusal.Conflict("The Order is at that Table already.");
        }

        // Both Tables' rows, in one order whichever way the move goes, so two moves never wait on each other; Rounds
        // and Payments at either Table wait for the move.
        await using var transaction = await db.Database.BeginTransactionAsync();
        Table? from = null, to = null;
        foreach (var id in new[] { tableId, toTableId }.Order())
        {
            var table = await db.Tables.LockSingleOrDefault(t => t.Id, id);
            if (id == tableId)
            {
                from = table;
            }
            else
            {
                to = table;
            }
        }

        if (from is not { DeletedAt: null } || to is not { DeletedAt: null })
        {
            return Refusal.NotFound();
        }

        if (await OpenOrderAt(from) is not { } order)
        {
            return Refusal.Conflict($"Table {from.Label} has no open Order to move.");
        }

        // A free Table has neither an Order nor Guests who joined it, waiting to send their first Round.
        if (await OpenOrderAt(to) is not null || await HasPhones(to))
        {
            return Refusal.Conflict($"Table {to.Label} isn't free: move to a Table no one is at.");
        }

        var visit = from.VisitId;
        await db.JoinedPhones
            .Where(p => p.TableId == from.Id && p.VisitId == visit)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.TableId, to.Id));
        order.TableId = to.Id;
        order.MovedAt = clock.GetUtcNow();
        to.VisitId = visit;
        from.StartNewVisit();

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new OrderMoved(db.RestaurantId, new TableVisit(visit));
    }

    /// <summary>The phones joined to the Table's current visit, first joined first; none that Staff removed.</summary>
    public async Task<Outcome<IReadOnlyList<JoinedPhone>>> Phones(Guid tableId)
    {
        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        return await db.JoinedPhones
            .AsNoTracking()
            .Where(p => p.TableId == table.Id && p.VisitId == table.VisitId && p.RemovedAt == null)
            .OrderBy(p => p.JoinedAt)
            .ThenBy(p => p.Id)
            .ToListAsync();
    }

    /// <summary>
    /// Removes a phone from the Table's current visit, for a reason, such as a stranger's: it no longer sees or orders
    /// to the Table, and it can't rejoin the visit. It may join the Table's next one.
    /// </summary>
    public async Task<Outcome<TableVisit>> RemovePhone(Guid tableId, Guid phoneId, string? reason, StaffHand by)
    {
        if (WhyNot(reason) is { } badReason)
        {
            return badReason;
        }

        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        var phone = await db.JoinedPhones.SingleOrDefaultAsync(p =>
            p.Id == phoneId && p.TableId == table.Id && p.VisitId == table.VisitId && p.RemovedAt == null);
        if (phone is null)
        {
            return Refusal.NotFound();
        }

        phone.RemovedAt = clock.GetUtcNow();
        phone.RemoveReason = reason!.Trim();
        phone.RemovedByStaffId = by.StaffMemberId;
        phone.RemovedByName = by.Name;
        phone.Cart = [];
        await db.SaveChangesAsync();

        return new TableVisit(table.VisitId);
    }

    private Task<bool> HasPhones(Table table) =>
        db.JoinedPhones.AnyAsync(p => p.TableId == table.Id && p.VisitId == table.VisitId && p.RemovedAt == null);

    private Task<Order?> OpenOrderAt(Table table) =>
        db.Orders.SingleOrDefaultAsync(o => o.TableId == table.Id && o.ClosedAt == null);

    private static Refusal? WhyNot(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? NoReason
        : reason.Trim().Length > MaxReasonLength ? LongReason
        : null;
}
