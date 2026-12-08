using Khaidai.Core.Data;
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

/// <summary>A sent Round as the Table sees it; <paramref name="Mine"/> when the phone looking sent it.</summary>
public sealed record OrderRound(Round Round, string By, bool Mine, RoundStatus Status);

/// <summary>Where a Round is, as Guests see it.</summary>
public enum RoundStatus
{
    /// <summary>It arrived; the Kitchen hasn't Accepted it yet.</summary>
    WaitingForKitchen,
}

/// <summary>The Table's visit, whose phones are told live when something in it changes.</summary>
public sealed record TableVisit(Guid VisitId);

/// <summary>
/// The Order one Table's phones share: each phone publishes its Cart for the rest to see, and only its own; only
/// phones that entered the Table Code see any of it. The unit of work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class TableOrder(KhaidaiDb db, TableJoining joining)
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
            .Where(p => p.TableId == table.Id && p.VisitId == table.VisitId && p.Id != me.Id)
            .OrderBy(p => p.JoinedAt)
            .ToListAsync();

        var rounds = await (
                from round in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
                join order in db.Orders on round.OrderId equals order.Id
                where order.TableId == table.Id && order.ClosedAt == null
                orderby round.SentAt
                select round)
            .ToListAsync();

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
                    RoundStatus.WaitingForKitchen))
                .ToList());
    }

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
