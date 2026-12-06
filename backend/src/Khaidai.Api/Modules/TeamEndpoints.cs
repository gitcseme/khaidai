using System.Security.Claims;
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
            Answer(await staff.ClearPin(user.HeldStaffRoles(), id), user));
        team.MapPut("/{id:guid}/roles", ChangeRoles);
        team.MapPost("/{id:guid}/deactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            Answer(await staff.Deactivate(user.HeldStaffRoles(), id), user));
        team.MapPost("/{id:guid}/reactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            Answer(await staff.Reactivate(user.HeldStaffRoles(), id), user));
    }

    private static async Task<IResult> Add(AddStaffRequest request, ClaimsPrincipal user, StaffTeam staff)
    {
        if (StaffRoleNames.Parse(request.Roles ?? []) is not { } roles)
        {
            return UnknownRole();
        }

        var result = await staff.Add(user.HeldStaffRoles(), request.Name ?? "", request.Phone ?? "", roles);

        return result is TeamResult.Done done
            ? Results.Created($"/api/staff/team/{done.Member.Id}", ToDto(done.Member, user.HeldStaffRoles()))
            : Answer(result, user);
    }

    private static async Task<IResult> ChangeRoles(
        Guid id,
        RolesRequest request,
        ClaimsPrincipal user,
        StaffTeam staff) =>
        StaffRoleNames.Parse(request.Roles ?? []) is { } roles
            ? Answer(await staff.ChangeRoles(user.HeldStaffRoles(), id, roles), user)
            : UnknownRole();

    private static IResult Answer(TeamResult result, ClaimsPrincipal user) => result switch
    {
        TeamResult.Done done => Results.Ok(ToDto(done.Member, user.HeldStaffRoles())),
        TeamResult.NotFound => Results.NotFound(),
        TeamResult.NotAllowed => Results.Problem(
            "Only an Owner manages Managers and Owners.",
            statusCode: StatusCodes.Status403Forbidden),
        TeamResult.Invalid invalid =>
            Results.Problem(invalid.Reason, statusCode: StatusCodes.Status422UnprocessableEntity),
        TeamResult.PhoneTaken => Results.Problem(
            "That phone number already signs in a Staff member, here or at another Restaurant.",
            statusCode: StatusCodes.Status409Conflict),
        TeamResult.LastOwner => Results.Problem(
            "The Restaurant needs an active Owner. Add another Owner first.",
            statusCode: StatusCodes.Status409Conflict),
        TeamResult.Deactivated => Results.Problem(
            "They are deactivated. Reactivate them first.",
            statusCode: StatusCodes.Status409Conflict),
        _ => throw new InvalidOperationException($"Unhandled result {result}."),
    };

    private static IResult UnknownRole() =>
        Results.Problem(StaffRoleNames.Unknown, statusCode: StatusCodes.Status422UnprocessableEntity);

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
