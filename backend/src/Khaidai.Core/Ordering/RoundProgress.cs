using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>The Kitchen or Staff changed a Round of the Table's <paramref name="Visit"/>, whose phones see it.</summary>
public sealed record RoundChanged(Guid RestaurantId, TableVisit Visit) : Happening;

/// <summary>
/// The Kitchen works a Round of an open Order through its statuses: Accept with an ETA, change the ETA, Ready; or
/// Voids it whole before Accepting it. Staff Void its items until the Bill is paid. Each change is recorded against
/// who made it, and the Table's phones follow it. Two screens acting on one Round at once take turns. The unit of
/// work is scoped to the Restaurant already.
/// </summary>
public sealed class RoundProgress(KhaidaiDb db, IHappenings happenings, TimeProvider clock)
{
    public Task<Outcome<Saved>> Accept(KitchenHand by, Guid roundId, int etaMinutes) =>
        Change(roundId, (round, now) => round.Accept(etaMinutes, by, now));

    public Task<Outcome<Saved>> ChangeEta(KitchenHand by, Guid roundId, int etaMinutes) =>
        Change(roundId, (round, now) => round.ChangeEta(etaMinutes, by, now));

    public Task<Outcome<Saved>> MarkReady(KitchenHand by, Guid roundId) =>
        Change(roundId, (round, now) => round.MarkReady(by, now));

    /// <summary>Voids the whole Round, before it is Accepted, for one of the fixed reasons.</summary>
    public Task<Outcome<Saved>> Void(KitchenHand by, Guid roundId, VoidReason reason) =>
        Change(roundId, (round, now) => round.Void(reason, by, now));

    /// <summary>Voids one item of the Round, at any status until the Bill is paid, for a reason from the list.</summary>
    public Task<Outcome<Saved>> VoidItem(StaffHand by, Guid roundId, Guid lineId, VoidReason reason) =>
        Change(roundId, (round, now) => round.VoidItem(lineId, reason, by, now));

    /// <summary>Takes back the Round's last step: Accept, an ETA change or Ready.</summary>
    public Task<Outcome<Saved>> Undo(KitchenHand by, Guid roundId) =>
        Change(roundId, (round, now) => round.Undo(by, now));

    /// <summary>
    /// Applies <paramref name="change"/> to the Round with the row locked, so it sees the Round as it is now; once
    /// saved, everyone who shows the Round hears it changed.
    /// </summary>
    private async Task<Outcome<Saved>> Change(Guid roundId, Func<Round, DateTimeOffset, Refusal?> change)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        if (await db.Rounds.LockSingleOrDefault(r => r.Id, roundId) is not { } round)
        {
            return Refusal.NotFound();
        }

        await db.Entry(round).Collection(r => r.Lines).LoadAsync();

        // Until the Bill is paid the Order stays open; once it closes, its Rounds are settled.
        var visit = await (
                from order in db.Orders.Open()
                join table in db.Tables on order.TableId equals table.Id
                where order.Id == round.OrderId
                select (Guid?)table.VisitId)
            .SingleOrDefaultAsync();
        if (visit is null)
        {
            return Refusal.NotFound();
        }

        if (change(round, clock.GetUtcNow()) is { } refusal)
        {
            return refusal;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await happenings.Tell(new RoundChanged(db.RestaurantId, new TableVisit(visit.Value)));

        return Saved.Now;
    }
}
