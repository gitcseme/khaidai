using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>Why a sent line wasn't copied to the Cart.</summary>
public enum SkipReason
{
    /// <summary>Staff Voided it, or the whole Round.</summary>
    Voided,

    /// <summary>Kitchen has marked it Sold Out for the rest of the business day.</summary>
    SoldOut,

    /// <summary>
    /// It can't be ordered as it was now: Hidden, outside its Category's Serving Hours, or its Options changed.
    /// </summary>
    NotOrderable,
}

/// <summary>A sent line left out of the copy, by its frozen name.</summary>
public sealed record SkippedPick(Bilingual Name, SkipReason Reason);

/// <summary>Picks copied from a sent Round, for the phone to put in its Cart, and what was left out.</summary>
public sealed record CopiedPicks(IReadOnlyList<CartLine> Lines, IReadOnlyList<SkippedPick> Skipped);

/// <summary>
/// Guests reorder from the Rounds their Table sent: "+ Me too" on one line, or a whole Round, their own included. Only
/// a Round the kitchen has received, of the Table's open Order, is copied: the Order stays open until the Bill is
/// paid. The Cart lives on the phone, so copying only says what to put in it, by the Menu as it is now. The unit of
/// work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class RoundCopying(KhaidaiDb db, TableJoining joining, OrderableMenu orderable)
{
    /// <summary>
    /// The picks to copy from a Round of the Table: every line of it, with its quantity, Options and note; or, for
    /// "+ Me too", the one line <paramref name="lineId"/>, once, with its Options but not its Guest's note.
    /// </summary>
    public async Task<Outcome<CopiedPicks>> Copy(string tableKey, string deviceToken, Guid roundId, Guid? lineId = null)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is null)
        {
            return TableJoining.NotJoined;
        }

        var round = await (
                from r in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
                join order in db.Orders on r.OrderId equals order.Id
                where r.Id == roundId && order.TableId == table.Id && order.ClosedAt == null
                select r)
            .AsNoTracking()
            .SingleOrDefaultAsync();
        if (round is null)
        {
            return Refusal.NotFound();
        }

        var lines = round.Lines.Where(l => lineId is null || l.Id == lineId).OrderBy(l => l.Position).ToList();
        if (lines.Count == 0)
        {
            return Refusal.NotFound();
        }

        var items = await orderable.AsGuestsSeeNow(lines.Select(l => l.MenuItemId).Distinct().ToList());
        var copied = new List<CartLine>();
        var skipped = new List<SkippedPick>();

        foreach (var line in lines)
        {
            var optionIds = line.Options.OrderBy(o => o.Position).Select(o => o.OptionId).ToList();
            var why = round.Status == RoundStatus.Voided || line.Voided ? SkipReason.Voided
                : !items.TryGetValue(line.MenuItemId, out var item) ? SkipReason.NotOrderable
                : item.SoldOut ? SkipReason.SoldOut
                : !item.CanOrder || item.Item.Pick(optionIds) is Outcome<PickedItem>.Refused ? SkipReason.NotOrderable
                : (SkipReason?)null;

            if (why is { } reason)
            {
                skipped.Add(new SkippedPick(line.Name, reason));
                continue;
            }

            copied.Add(new CartLine
            {
                MenuItemId = line.MenuItemId,
                Quantity = lineId is null ? line.Quantity : 1,
                OptionIds = optionIds,
                Note = lineId is null ? line.Note : null,
            });
        }

        return new CopiedPicks(copied, skipped);
    }
}
