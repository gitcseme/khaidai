using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// Where a Table's Waiter Call stands, as every phone there sees it: none, Called by a Guest, or Coming once a Staff
/// member tapped "Going". No Staff name reaches the phones.
/// </summary>
public enum WaiterCallStatus
{
    None,
    Called,
    Coming,
}

/// <param name="By">While Called, its Guest's display name.</param>
/// <param name="Mine">While Called, whether the phone looking made the call.</param>
/// <param name="CallAgainAt">While Coming, when a phone at the Table may call again.</param>
public sealed record TableWaiterCall(WaiterCallStatus Status, string? By, bool Mine, DateTimeOffset? CallAgainAt);

/// <summary>A Table's Waiter Call as Waiters, Cashiers and Managers see it: ringing, or just answered.</summary>
/// <param name="By">The display name of the Guest who called.</param>
/// <param name="GoingBy">Once answered, the Staff member who tapped "Going"; null while it rings.</param>
public sealed record StaffWaiterCall(
    Guid Id,
    Guid TableId,
    string Table,
    string By,
    DateTimeOffset CalledAt,
    string? GoingBy,
    DateTimeOffset? GoingAt);

/// <summary>
/// A Waiter Call at the Table's <paramref name="Visit"/> rang, was answered or was cancelled; never when a tap only
/// found the Table's call open already.
/// </summary>
public sealed record WaiterCallChanged(Guid RestaurantId, TableVisit Visit) : Happening;

/// <summary>A Waiter Call at the Table whose current visit it belongs to.</summary>
internal sealed class CallAtTable
{
    public required WaiterCall Call { get; init; }

    public required Table Table { get; init; }
}

/// <summary>
/// "Call Waiter": a joined phone calls with one tap, and the Table lights up on Waiter, Cashier and Manager screens
/// until someone taps "Going". A Table has at most one open call; a phone there may call again a minute after the
/// last one was answered. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class WaiterCalls(KhaidaiDb db, IHappenings happenings, TimeProvider clock)
{
    private static readonly Refusal JustAnswered =
        Refusal.Conflict("A waiter is coming. You can call again a minute after Staff answered.");

    private static readonly Refusal NothingToCancel = Refusal.Conflict("There is no Waiter Call to cancel.");

    private static readonly Refusal NotYours = Refusal.NotAllowed("Only the Guest who called can cancel the call.");

    /// <summary>
    /// Every Waiter Call of a Table's current visit. A call belongs to its visit, not to a Table: it follows a moved
    /// Order, and once the Order closes and the Table starts a new visit, nobody sees it again, so it is closed.
    /// </summary>
    internal static IQueryable<CallAtTable> AtCurrentVisits(KhaidaiDb db) =>
        from call in db.WaiterCalls
        join table in db.Tables on call.VisitId equals table.VisitId
        where table.DeletedAt == null
        select new CallAtTable { Call = call, Table = table };

    /// <summary>
    /// The seated phone calls a waiter to its Table; a tap while a call is open only finds it, and changes nothing.
    /// </summary>
    public async Task<Outcome<Saved>> Call(SeatedPhone seated)
    {
        var (table, phone) = (seated.Table, seated.Phone);
        var visit = seated.Visit;
        var latest = await Latest(table.VisitId);
        if (latest is { IsOpen: true })
        {
            return Saved.Now;
        }

        var now = clock.GetUtcNow();
        if (latest?.GoingAt is { } goingAt && now < goingAt + WaiterCall.CallAgainAfter)
        {
            return JustAnswered;
        }

        db.WaiterCalls.Add(new WaiterCall
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            VisitId = table.VisitId,
            JoinedPhoneId = phone.Id,
            GuestName = phone.Name,
            CalledAt = now,
        });

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is not null)
        {
            // Another phone at the Table called at the same moment: its call is the Table's one.
            return Saved.Now;
        }

        return await Changed(visit);
    }

    /// <summary>The caller takes back their open call, such as after a mistaken tap.</summary>
    public async Task<Outcome<Saved>> Cancel(SeatedPhone seated)
    {
        if (await Latest(seated.Table.VisitId) is not { IsOpen: true } call)
        {
            return NothingToCancel;
        }

        if (call.JoinedPhoneId != seated.Phone.Id)
        {
            return NotYours;
        }

        call.CancelledAt = clock.GetUtcNow();
        await db.SaveChangesAsync();

        return await Changed(seated.Visit);
    }

    /// <summary>The Table's Waiter Call as the seated phone sees it.</summary>
    public async Task<TableWaiterCall> AtTable(SeatedPhone seated)
    {
        var now = clock.GetUtcNow();

        return await Latest(seated.Table.VisitId) switch
        {
            { IsOpen: true } open => new TableWaiterCall(
                WaiterCallStatus.Called,
                open.GuestName,
                open.JoinedPhoneId == seated.Phone.Id,
                CallAgainAt: null),
            { GoingAt: { } goingAt } when now < goingAt + WaiterCall.CallAgainAfter =>
                new TableWaiterCall(WaiterCallStatus.Coming, null, false, goingAt + WaiterCall.CallAgainAfter),
            _ => new TableWaiterCall(WaiterCallStatus.None, null, false, null),
        };
    }

    /// <summary>
    /// Every Table's Waiter Call that still rings, the longest waiting first, then those answered within the last
    /// minute, so the team sees who is going.
    /// </summary>
    public async Task<List<StaffWaiterCall>> Open()
    {
        var answeredSince = clock.GetUtcNow() - WaiterCall.CallAgainAfter;

        return await AtCurrentVisits(db)
            .Where(c => c.Call.CancelledAt == null && (c.Call.GoingAt == null || c.Call.GoingAt > answeredSince))
            .OrderBy(c => c.Call.GoingAt != null)
            .ThenBy(c => c.Call.CalledAt)
            .Select(c => new StaffWaiterCall(
                c.Call.Id,
                c.Table.Id,
                c.Table.Label,
                c.Call.GuestName,
                c.Call.CalledAt,
                c.Call.GoingByName,
                c.Call.GoingAt))
            .ToListAsync();
    }

    /// <summary>
    /// "Going": the Staff member answers the call, which stops it ringing, and it is recorded against them. The
    /// phones at the Table see that a waiter is coming.
    /// </summary>
    public async Task<Outcome<Saved>> Going(Guid callId, StaffHand by)
    {
        var found = await AtCurrentVisits(db)
            .Where(c => c.Call.Id == callId)
            .Select(c => c.Call)
            .SingleOrDefaultAsync();

        switch (found)
        {
            case null:
                // Its visit ended: the Order closed, so there is nobody to go to.
                return Refusal.NotFound();
            case { GoingByName: { } going }:
                return Refusal.Conflict($"{going} is going already.");
            case { CancelledAt: not null }:
                return Refusal.Conflict("The Guest cancelled the call.");
        }

        found.GoingAt = clock.GetUtcNow();
        found.GoingByStaffId = by.StaffMemberId;
        found.GoingByName = by.Name;
        await db.SaveChangesAsync();

        return await Changed(new TableVisit(found.VisitId));
    }

    /// <summary>Once saved, the call changed: the Table's phones and the screens that light Tables up hear of it.</summary>
    private async Task<Outcome<Saved>> Changed(TableVisit visit)
    {
        await happenings.Tell(new WaiterCallChanged(db.RestaurantId, visit));

        return Saved.Now;
    }

    /// <summary>The visit's latest call that its caller didn't cancel, if any.</summary>
    private Task<WaiterCall?> Latest(Guid visitId) =>
        db.WaiterCalls
            .Where(c => c.VisitId == visitId && c.CancelledAt == null)
            .OrderByDescending(c => c.CalledAt)
            .FirstOrDefaultAsync();
}
