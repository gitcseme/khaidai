using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>The Team screen: Managers and Owners add Staff, change Roles, clear PINs and deactivate people.</summary>
public static class TeamEndpoints
{
    public sealed record AddStaffRequest(string Name, string Phone, IReadOnlyList<string> Roles);

    public sealed record RolesRequest(IReadOnlyList<string> Roles);

    /// <param name="CanManage">Whether the signed-in Staff member may manage them (the Role table).</param>
    public sealed record TeamMemberDto(
        Guid Id,
        string Name,
        string Phone,
        IReadOnlyList<string> Roles,
        bool Active,
        string Pin,
        DateTimeOffset? ClaimableUntil,
        DateTimeOffset? LockedUntil,
        bool LockedUntilPinCleared,
        bool CanManage);

    public static void MapTeam(this IEndpointRouteBuilder app)
    {
        var team = app.MapStaffGroup("/api/staff/team").RequirePermission(StaffPermission.ManageStaff);

        team.MapGet("", async (ClaimsPrincipal user, StaffTeam staff) =>
        {
            var viewer = user.HeldStaffRoles();

            return (await staff.List()).Select(m => ToDto(m, viewer));
        });
        team.MapPost("", Add);
        team.MapPost("/{id:guid}/clear-pin", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            await staff.ClearPin(user.HeldStaffRoles(), id).Answer(m => AsSeenBy(m, user)));
        team.MapPut("/{id:guid}/roles", ChangeRoles);
        team.MapPost("/{id:guid}/deactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            await staff.Deactivate(user.HeldStaffRoles(), id).Answer(m => AsSeenBy(m, user)));
        team.MapPost("/{id:guid}/reactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            await staff.Reactivate(user.HeldStaffRoles(), id).Answer(m => AsSeenBy(m, user)));
    }

    private static async Task<IResult> Add(AddStaffRequest request, ClaimsPrincipal user, StaffTeam staff)
    {
        if (StaffRoleNames.Parse(request.Roles ?? []) is not { } roles)
        {
            return UnknownRole();
        }

        var viewer = user.HeldStaffRoles();

        return await staff.Add(viewer, request.Name ?? "", request.Phone ?? "", roles)
            .Answer(m => Results.Created($"/api/staff/team/{m.Id}", ToDto(m, viewer)));
    }

    private static async Task<IResult> ChangeRoles(
        Guid id,
        RolesRequest request,
        ClaimsPrincipal user,
        StaffTeam staff) =>
        StaffRoleNames.Parse(request.Roles ?? []) is { } roles
            ? await staff.ChangeRoles(user.HeldStaffRoles(), id, roles).Answer(m => AsSeenBy(m, user))
            : UnknownRole();

    /// <summary>The changed Staff member, as the signed-in Staff member's Team screen shows them.</summary>
    private static IResult AsSeenBy(TeamMember member, ClaimsPrincipal user) =>
        Results.Ok(ToDto(member, user.HeldStaffRoles()));

    private static IResult UnknownRole() => Answers.Problem(Refusal.Invalid(StaffRoleNames.Unknown));

    /// <summary>A Staff member as <paramref name="viewer"/>'s Team screen shows them.</summary>
    private static TeamMemberDto ToDto(TeamMember m, StaffRoles viewer) => new(
        m.Id,
        m.Name,
        m.Phone,
        StaffRoleNames.Of(m.Roles),
        m.Active,
        m.Pin.ToString(),
        m.ClaimableUntil,
        m.LockedUntil,
        m.LockedUntilPinCleared,
        StaffTeam.CanManage(viewer, m.Roles));
}
