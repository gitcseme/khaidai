using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Staff;

/// <summary>Who is signed in on a device, as every request sees it.</summary>
public sealed record SignedInStaff(
    Guid SessionId,
    Guid StaffMemberId,
    string Name,
    Guid RestaurantId,
    string RestaurantSlug,
    StaffRoles Roles,
    DateTimeOffset? StepUpUntil);

/// <param name="RenewedUntil">Set when this request slid the session on, so the device's cookie should too.</param>
public sealed record ResumedSession(SignedInStaff Staff, DateTimeOffset? RenewedUntil);

/// <summary>Finds the session behind a device's token, and keeps a device in use signed in.</summary>
public sealed class StaffSessions(KhaidaiDb db, IDbContextFactory<KhaidaiDb> units, TimeProvider clock)
{
    /// <summary>Slide the window at most this often, so not every request writes to the database.</summary>
    private static readonly TimeSpan RenewEvery = TimeSpan.FromHours(1);

    /// <summary>
    /// Who is signed in with this token; null if nobody is. It works in a unit of work of its own, so the
    /// request's stays unscoped: a device may carry a Staff session to a Table or the back office, which work for
    /// another Restaurant.
    /// </summary>
    public async Task<ResumedSession?> Resume(string token)
    {
        var tokenHash = SessionToken.HashOf(token);
        var now = clock.GetUtcNow();

        await using var unit = await units.CreateDbContextAsync();
        if (!await unit.ScopeToRestaurantOfStaffSession(tokenHash))
        {
            return null;
        }

        var found = await (
                from session in unit.StaffSessions
                join member in unit.StaffMembers on session.StaffMemberId equals member.Id
                join restaurant in unit.Restaurants on member.RestaurantId equals restaurant.Id
                where session.TokenHash == tokenHash && session.ExpiresAt > now && member.DeactivatedAt == null
                select new
                {
                    Session = session,
                    Staff = new SignedInStaff(
                        session.Id,
                        member.Id,
                        member.Name,
                        restaurant.Id,
                        restaurant.Slug,
                        member.Roles,
                        session.StepUpUntil),
                })
            .SingleOrDefaultAsync();

        if (found is null)
        {
            return null;
        }

        var renewed = now + StaffSession.SlidingWindow;
        if (renewed - found.Session.ExpiresAt < RenewEvery)
        {
            return new ResumedSession(found.Staff, RenewedUntil: null);
        }

        found.Session.ExpiresAt = renewed;
        await unit.SaveChangesAsync();

        return new ResumedSession(found.Staff, renewed);
    }

    /// <summary>Signs this device out; the request is scoped to the Staff member's Restaurant already.</summary>
    public Task End(Guid sessionId) =>
        db.StaffSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();
}
