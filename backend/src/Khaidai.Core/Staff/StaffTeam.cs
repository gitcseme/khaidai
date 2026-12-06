using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Staff;

/// <summary>A Staff member as the Team screen shows them to Managers and Owners.</summary>
public sealed record TeamMember(
    Guid Id,
    string Name,
    string Phone,
    StaffRoles Roles,
    bool Active,
    PinState Pin,
    DateTimeOffset? ClaimableUntil,
    DateTimeOffset? LockedUntil,
    bool LockedUntilPinCleared);

public enum PinState
{
    Chosen,

    /// <summary>Not chosen yet, and the account can still be claimed.</summary>
    Waiting,

    /// <summary>Not chosen within the claim window; someone has to clear the PIN again.</summary>
    Expired,
}

public abstract record TeamResult
{
    public sealed record Done(TeamMember Member) : TeamResult;

    public sealed record NotFound : TeamResult;

    /// <summary>The signed-in Staff member's Roles don't allow this (the Role table).</summary>
    public sealed record NotAllowed : TeamResult;

    public sealed record Invalid(string Reason) : TeamResult;

    /// <summary>The phone number already signs in a Staff member, here or at another Restaurant.</summary>
    public sealed record PhoneTaken : TeamResult;

    /// <summary>The Restaurant would be left without an active Owner.</summary>
    public sealed record LastOwner : TeamResult;

    /// <summary>Deactivated: reactivate them first.</summary>
    public sealed record Deactivated : TeamResult;
}

/// <summary>
/// Managers and Owners run their Restaurant's Staff (the Role table): Managers manage Kitchen, Waiter and
/// Cashier Staff; only Owners manage anyone who is, or would become, a Manager or Owner.
/// </summary>
public sealed class StaffTeam(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>What a change returns when nothing stands in its way.</summary>
    private static readonly Task<TeamResult?> NoObjection = Task.FromResult<TeamResult?>(null);

    public async Task<IReadOnlyList<TeamMember>> List()
    {
        var members = await db.StaffMembers.OrderBy(m => m.Name).ToListAsync();
        var now = clock.GetUtcNow();

        return members.Select(m => ToTeamMember(m, now)).ToList();
    }

    public async Task<TeamResult> Add(StaffRoles actor, string name, string phone, StaffRoles roles)
    {
        if (WhyInvalid(name, phone, roles) is { } reason)
        {
            return new TeamResult.Invalid(reason);
        }

        if (!CanManage(actor, roles))
        {
            return new TeamResult.NotAllowed();
        }

        var now = clock.GetUtcNow();
        var member = StaffMember.Add(db.RestaurantId, name.Trim(), phone, roles, now);
        db.StaffMembers.Add(member);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is not null)
        {
            return new TeamResult.PhoneTaken();
        }

        return new TeamResult.Done(ToTeamMember(member, now));
    }

    /// <summary>
    /// For a forgotten PIN or a locked account: forgets the PIN and any lockout, and signs them out everywhere.
    /// They choose a new PIN within 24 hours.
    /// </summary>
    public Task<TeamResult> ClearPin(StaffRoles actor, Guid id) =>
        Change(actor, id, signOut: true, (member, now) =>
        {
            if (!member.IsActive)
            {
                return Task.FromResult<TeamResult?>(new TeamResult.Deactivated());
            }

            member.ClearPin(now);

            return NoObjection;
        });

    /// <summary>
    /// Removes a Staff member from the team: they are signed out and can't sign in, but the account, its
    /// history and its phone number stay. The last active Owner can't be removed.
    /// </summary>
    public Task<TeamResult> Deactivate(StaffRoles actor, Guid id) =>
        Change(actor, id, signOut: true, async (member, now) =>
        {
            if (member.IsActive && member.Roles.HasFlag(StaffRoles.Owner) && !await HasAnotherActiveOwner(id))
            {
                return new TeamResult.LastOwner();
            }

            member.Deactivate(now);

            return null;
        });

    /// <summary>
    /// Gives a Staff member other Roles, which count from their next request. Only an Owner gives or takes away
    /// the Manager or Owner Role, and the last active Owner keeps the Owner Role.
    /// </summary>
    public Task<TeamResult> ChangeRoles(StaffRoles actor, Guid id, StaffRoles roles)
    {
        if (roles == StaffRoles.None)
        {
            return Task.FromResult<TeamResult>(new TeamResult.Invalid("A Staff member needs at least one Role."));
        }

        if (!CanManage(actor, roles))
        {
            return Task.FromResult<TeamResult>(new TeamResult.NotAllowed());
        }

        return Change(actor, id, signOut: false, async (member, _) =>
        {
            if (!member.IsActive)
            {
                return new TeamResult.Deactivated();
            }

            var losesOwner = member.Roles.HasFlag(StaffRoles.Owner) && !roles.HasFlag(StaffRoles.Owner);
            if (losesOwner && member.IsActive && !await HasAnotherActiveOwner(id))
            {
                return new TeamResult.LastOwner();
            }

            member.Roles = roles;

            return null;
        });
    }

    /// <summary>Brings a deactivated Staff member back; they choose a new PIN within 24 hours.</summary>
    public Task<TeamResult> Reactivate(StaffRoles actor, Guid id) =>
        Change(actor, id, signOut: false, (member, now) =>
        {
            member.Reactivate(now);

            return NoObjection;
        });

    /// <summary>
    /// Loads a member of this Restaurant, checks the actor may manage them, and saves the change, or the
    /// objection <paramref name="change"/> returns instead. With <paramref name="signOut"/>, their sessions end.
    /// Changes to one Restaurant's team happen one at a time, so two Owners removing each other at once can't
    /// leave the Restaurant without an Owner.
    /// </summary>
    private async Task<TeamResult> Change(
        StaffRoles actor,
        Guid id,
        bool signOut,
        Func<StaffMember, DateTimeOffset, Task<TeamResult?>> change)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Restaurants.LockSingleOrDefault(r => r.Id, db.RestaurantId);

        var member = await db.StaffMembers.SingleOrDefaultAsync(m => m.Id == id);
        if (member is null)
        {
            return new TeamResult.NotFound();
        }

        if (!CanManage(actor, member.Roles))
        {
            return new TeamResult.NotAllowed();
        }

        var now = clock.GetUtcNow();
        if (await change(member, now) is { } objection)
        {
            return objection;
        }

        await db.SaveChangesAsync();

        if (signOut)
        {
            await db.StaffSessions.Where(s => s.StaffMemberId == id).ExecuteDeleteAsync();
        }

        await transaction.CommitAsync();

        return new TeamResult.Done(ToTeamMember(member, now));
    }

    private Task<bool> HasAnotherActiveOwner(Guid id) =>
        db.StaffMembers.AnyAsync(m =>
            m.Id != id && m.DeactivatedAt == null && (m.Roles & StaffRoles.Owner) == StaffRoles.Owner);

    /// <summary>The Roles <paramref name="actor"/> may give, and so whose holders they may manage.</summary>
    public static StaffRoles ManageableBy(StaffRoles actor) =>
        Enum.GetValues<StaffRoles>()
            .Where(role => role != StaffRoles.None && CanManage(actor, role))
            .Aggregate(StaffRoles.None, (roles, role) => roles | role);

    /// <summary>Managers manage Kitchen, Waiter and Cashier Staff; Managers and Owners need an Owner.</summary>
    public static bool CanManage(StaffRoles actor, StaffRoles target)
    {
        const StaffRoles ManagersAndOwners = StaffRoles.Manager | StaffRoles.Owner;
        var needed = (target & ManagersAndOwners) != 0
            ? StaffPermission.ManageManagersAndOwners
            : StaffPermission.ManageStaff;

        return (actor & StaffPermissions.AllowedRoles(needed)) != 0;
    }

    private static string? WhyInvalid(string name, string phone, StaffRoles roles)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "A Staff member needs a name.";
        }

        if (!PhoneNumber.IsMobile(phone))
        {
            return "A Staff member needs a Bangladeshi mobile number, like 01712345678.";
        }

        return roles == StaffRoles.None ? "A Staff member needs at least one Role." : null;
    }

    private static TeamMember ToTeamMember(StaffMember m, DateTimeOffset now) => new(
        m.Id,
        m.Name,
        m.Phone,
        m.Roles,
        m.IsActive,
        m.PinHash is not null ? PinState.Chosen : m.CanChoosePin(now) ? PinState.Waiting : PinState.Expired,
        m.PinHash is null ? m.ClaimableUntil : null,
        m.Lockout.LockedAt(now),
        m.LockedUntilPinCleared);
}
