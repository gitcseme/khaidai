using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <param name="By">The display name of the Guest who sent it.</param>
/// <param name="ReadyInSeconds">While Cooking, how long until its ETA runs out.</param>
/// <param name="Undo">What the Staff member looking may undo now; null when nothing.</param>
public sealed record QueuedRound(
    Guid Id,
    Guid OrderId,
    string Table,
    string By,
    DateTimeOffset SentAt,
    RoundStatus Status,
    int? EtaMinutes,
    int? ReadyInSeconds,
    KitchenUndo? Undo,
    VoidReason? VoidReason,
    IReadOnlyList<QueuedLine> Lines);

/// <param name="Options">The picked Options' names, in Menu order, as they were when the Round arrived.</param>
/// <param name="Note">The Guest's note, such as "less oil"; null when there is none.</param>
public sealed record QueuedLine(
    string Name,
    int Quantity,
    long UnitPricePoisha,
    IReadOnlyList<string> Options,
    string? Note);

/// <summary>
/// What the Kitchen screen shows: every Round of the Restaurant's open Orders, oldest first, each with where it is.
/// The unit of work is scoped to that Restaurant already.
/// </summary>
public sealed class KitchenQueue(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>The queue as <paramref name="hand"/> sees it: what they may undo depends on their Roles.</summary>
    public async Task<IReadOnlyList<QueuedRound>> Rounds(KitchenHand hand)
    {
        var rows = await (
                from round in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
                join order in db.Orders on round.OrderId equals order.Id
                join table in db.Tables on order.TableId equals table.Id
                where order.ClosedAt == null
                orderby round.SentAt
                select new { Round = round, TableLabel = table.Label })
            .ToListAsync();

        var now = clock.GetUtcNow();

        return rows
            .Select(row => ToDto(row.Round, row.TableLabel, hand, now))
            .ToList();
    }

    private static QueuedRound ToDto(Round round, string tableLabel, KitchenHand hand, DateTimeOffset now)
    {
        var lines = round.Lines
            .OrderBy(l => l.Position)
            .Select(l => new QueuedLine(
                l.Name.Display,
                l.Quantity,
                l.UnitPricePoisha,
                l.Options.OrderBy(o => o.Position).Select(o => o.Name.Display).ToList(),
                l.Note))
            .ToList();

        return new QueuedRound(
            round.Id,
            round.OrderId,
            tableLabel,
            round.GuestName ?? "",
            round.SentAt,
            round.Status,
            round.EtaMinutes,
            round.ReadyInSeconds(now),
            round.UndoFor(hand, now),
            round.VoidReason,
            lines);
    }
}
