using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

public sealed record KitchenRoundDto(
    Guid Id,
    Guid OrderId,
    string Table,
    DateTimeOffset SentAt,
    IReadOnlyList<KitchenLineDto> Lines);

/// <param name="Options">The picked Options' names, in Menu order, as they were when the Round arrived.</param>
/// <param name="Note">The Guest's note, such as "less oil"; null when there is none.</param>
public sealed record KitchenLineDto(
    string Name,
    int Quantity,
    long UnitPricePoisha,
    IReadOnlyList<string> Options,
    string? Note);

/// <summary>
/// What the Kitchen screen shows: every Round of the Restaurant's open Orders, oldest first. The unit of work is
/// scoped to that Restaurant already.
/// </summary>
public sealed class KitchenQueue(KhaidaiDb db)
{
    public async Task<IReadOnlyList<KitchenRoundDto>> Rounds()
    {
        var rows = await (
                from round in db.Rounds.Include(r => r.Lines).ThenInclude(l => l.Options).AsSplitQuery()
                join order in db.Orders on round.OrderId equals order.Id
                join table in db.Tables on order.TableId equals table.Id
                where order.ClosedAt == null
                orderby round.SentAt
                select new { Round = round, TableLabel = table.Label })
            .ToListAsync();

        return rows
            .Select(row => ToDto(row.Round, row.TableLabel))
            .ToList();
    }

    private static KitchenRoundDto ToDto(Round round, string tableLabel)
    {
        var lines = round.Lines
            .OrderBy(l => l.Position)
            .Select(l => new KitchenLineDto(
                l.Name.Display,
                l.Quantity,
                l.UnitPricePoisha,
                l.Options.OrderBy(o => o.Position).Select(o => o.Name.Display).ToList(),
                l.Note))
            .ToList();

        return new KitchenRoundDto(round.Id, round.OrderId, tableLabel, round.SentAt, lines);
    }
}
