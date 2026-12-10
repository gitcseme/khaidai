using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// What every phone at a Table sees of the Order they share: the others' Carts as they pick, and every Round.
/// <paramref name="Me"/> is this phone's display name; its own Cart stays on the phone, so it isn't among
/// <paramref name="Carts"/>.
/// </summary>
public sealed record TableOrderView(string Me, IReadOnlyList<GuestCart> Carts, IReadOnlyList<OrderRound> Rounds);

/// <summary>A Guest's Cart as their phone last published it; <paramref name="GuestId"/> stays one phone's.</summary>
public sealed record GuestCart(Guid GuestId, string Guest, IReadOnlyList<CartLine> Lines);

/// <summary>
/// A sent Round as the Table sees it; <paramref name="By"/> is its Guest's display name (empty when Staff sent it),
/// and <paramref name="Mine"/> when the phone looking sent it. While it is cooking, <paramref name="ReadyInSeconds"/>
/// is how long until its ETA runs out.
/// </summary>
public sealed record OrderRound(Round Round, string By, bool Mine, int? ReadyInSeconds);

/// <summary>
/// A Table and every Round of its open Order, oldest first, as Staff see them; with the Table's most recent paid
/// Bill, which a Manager may reopen, and its reopened Bills, waiting to be settled again.
/// </summary>
public sealed record StaffTableView(
    Table Table,
    Guid? OrderId,
    IReadOnlyList<Round> Rounds,
    TableBillRef? LastPaidBill,
    IReadOnlyList<TableBillRef> ReopenedBills);

/// <summary>A Bill a Table's visit paid, by its number.</summary>
public sealed record TableBillRef(Guid OrderId, int Number);

/// <summary>The Table's visit, whose phones are told live when something in it changes.</summary>
public sealed record TableVisit(Guid VisitId);

/// <summary>
/// The Order one Table's phones share: each phone publishes its Cart for the rest to see, and only its own; only
/// phones that entered the Table Code see any of it. The unit of work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class TableOrder(KhaidaiDb db, TableJoining joining, TimeProvider clock)
{
    /// <summary>The Order as this phone sees it, or why it may not.</summary>
    public async Task<Outcome<TableOrderView>> View(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is not { } me)
        {
            return TableJoining.NotJoined;
        }

        var others = await db.JoinedPhones
            .Where(p => p.TableId == table.Id && p.VisitId == table.VisitId && p.Id != me.Id && p.RemovedAt == null)
            .OrderBy(p => p.JoinedAt)
            .ToListAsync();

        var now = clock.GetUtcNow();
        var rounds = await OpenRounds(table.Id);

        return new TableOrderView(
            me.Name,
            others
                .Where(p => p.Cart.Count > 0)
                .Select(p => new GuestCart(p.Id, p.Name, p.Cart))
                .ToList(),
            rounds
                .Select(r => new OrderRound(
                    r,
                    r.GuestName ?? "",
                    r.DeviceToken == deviceToken,
                    r.ReadyInSeconds(now)))
                .ToList());
    }

    /// <summary>
    /// The Table's open Order as Staff see it, to send Rounds for its Guests and correct it; no Table with this id:
    /// not found.
    /// </summary>
    public async Task<Outcome<StaffTableView>> ForStaff(Guid tableId)
    {
        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == tableId && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        var orderId = await db.Orders
            .Where(o => o.TableId == table.Id && o.ClosedAt == null)
            .Select(o => (Guid?)o.Id)
            .SingleOrDefaultAsync();
        var lastPaid = await db.Orders
            .Where(o => o.TableId == table.Id && o.PaidAt != null)
            .OrderByDescending(o => o.PaidAt)
            .Select(o => new TableBillRef(o.Id, o.BillNumber!.Value))
            .FirstOrDefaultAsync();
        var reopened = await db.Orders
            .Where(o => o.TableId == table.Id && o.BillNumber != null && o.PaidAt == null)
            .OrderBy(o => o.BillNumber)
            .Select(o => new TableBillRef(o.Id, o.BillNumber!.Value))
            .ToListAsync();

        return new StaffTableView(table, orderId, await OpenRounds(table.Id), lastPaid, reopened);
    }

    /// <summary>Every Round of the Table's open Order, oldest first, with its lines; none when none is open.</summary>
    private Task<List<Round>> OpenRounds(Guid tableId) =>
        (
            from round in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
            join order in db.Orders on round.OrderId equals order.Id
            where order.TableId == tableId && order.ClosedAt == null
            orderby round.SentAt
            select round)
        .ToListAsync();

    /// <summary>
    /// Publishes this phone's Cart, as it is now on the phone, for the rest of the Table to see; it replaces what
    /// the phone published before, and never another phone's.
    /// </summary>
    public async Task<Outcome<TableVisit>> PublishCart(string tableKey, string deviceToken, IReadOnlyList<LineToSend> lines)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is not { } phone)
        {
            return TableJoining.NotJoined;
        }

        if (LineToSend.WhyNot(lines) is { } whyNot)
        {
            return whyNot;
        }

        phone.Cart = lines
            .Select(l => new CartLine
            {
                MenuItemId = l.MenuItemId,
                Quantity = l.Quantity,
                OptionIds = l.OptionIds.ToList(),
                Note = l.CleanNote,
            })
            .ToList();

        await db.SaveChangesAsync();

        return new TableVisit(table.VisitId);
    }
}
