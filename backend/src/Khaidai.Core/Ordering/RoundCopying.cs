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
public sealed class RoundCopying(KhaidaiDb db, LinesOnMenu menu)
{
    /// <summary>
    /// The picks to copy from a Round of the seated phone's Table: every line of it, with its quantity, Options and
    /// note; or, for "+ Me too", the one line <paramref name="lineId"/>, once, with its Options but not its Guest's
    /// note.
    /// </summary>
    public async Task<Outcome<CopiedPicks>> Copy(SeatedPhone seated, Guid roundId, Guid? lineId = null)
    {
        var table = seated.Table;
        var round = await (
                from r in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
                join order in db.Orders.Open() on r.OrderId equals order.Id
                where r.Id == roundId && order.TableId == table.Id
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

        var onMenu = await menu.Check(lines, l => l.MenuItemId, OptionIds);
        var copied = new List<CartLine>();
        var skipped = new List<SkippedPick>();

        foreach (var checkedLine in onMenu)
        {
            var line = checkedLine.Line;
            var why = round.Status == RoundStatus.Voided || line.Voided ? SkipReason.Voided
                : checkedLine.Item is { SoldOut: true } ? SkipReason.SoldOut
                : checkedLine is CheckedLine<RoundLine>.Priced { Item.CanOrder: true } ? (SkipReason?)null
                : SkipReason.NotOrderable;

            if (why is { } reason)
            {
                skipped.Add(new SkippedPick(line.Name, reason));
                continue;
            }

            copied.Add(new CartLine
            {
                MenuItemId = line.MenuItemId,
                Quantity = lineId is null ? line.Quantity : 1,
                OptionIds = OptionIds(line),
                Note = lineId is null ? line.Note : null,
            });
        }

        return new CopiedPicks(copied, skipped);
    }

    /// <summary>The Options picked on a sent line, in the order it was sent with them.</summary>
    private static List<Guid> OptionIds(RoundLine line) =>
        line.Options.OrderBy(o => o.Position).Select(o => o.OptionId).ToList();
}
