using System.Security.Claims;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>The Team screen: Managers and Owners add Staff, change Roles, clear PINs and deactivate people.</summary>
public static class TeamEndpoints
{
    private const StaffRoles AllRoles =
        StaffRoles.Kitchen | StaffRoles.Waiter | StaffRoles.Cashier | StaffRoles.Manager | StaffRoles.Owner;

    public sealed record AddStaffRequest(string Name, string Phone, IReadOnlyList<string> Roles);

    public sealed record RolesRequest(IReadOnlyList<string> Roles);

    public sealed record TeamMemberDto(
        Guid Id,
        string Name,
        string Phone,
        IReadOnlyList<string> Roles,
        bool Active,
        string Pin,
        DateTimeOffset? ClaimableUntil,
        DateTimeOffset? LockedUntil,
        bool LockedUntilPinCleared);

    public static void MapTeam(this IEndpointRouteBuilder app)
    {
        var team = app.MapStaffGroup("/api/staff/team").RequirePermission(StaffPermission.ManageStaff);

        team.MapGet("", async (StaffTeam staff) => (await staff.List()).Select(ToDto));
        team.MapPost("", Add);
        team.MapPost("/{id:guid}/clear-pin", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            Answer(await staff.ClearPin(user.HeldStaffRoles(), id)));
        team.MapPut("/{id:guid}/roles", ChangeRoles);
        team.MapPost("/{id:guid}/deactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            Answer(await staff.Deactivate(user.HeldStaffRoles(), id)));
        team.MapPost("/{id:guid}/reactivate", async (Guid id, ClaimsPrincipal user, StaffTeam staff) =>
            Answer(await staff.Reactivate(user.HeldStaffRoles(), id)));
    }

    private static async Task<IResult> Add(AddStaffRequest request, ClaimsPrincipal user, StaffTeam staff)
    {
        if (StaffClaims.ParseRoles(request.Roles ?? []) is not { } roles)
        {
            return UnknownRole();
        }

        var result = await staff.Add(user.HeldStaffRoles(), request.Name ?? "", request.Phone ?? "", roles);

        return result is TeamResult.Done done
            ? Results.Created($"/api/staff/team/{done.Member.Id}", ToDto(done.Member))
            : Answer(result);
    }

    private static async Task<IResult> ChangeRoles(
        Guid id,
        RolesRequest request,
        ClaimsPrincipal user,
        StaffTeam staff) =>
        StaffClaims.ParseRoles(request.Roles ?? []) is { } roles
            ? Answer(await staff.ChangeRoles(user.HeldStaffRoles(), id, roles))
            : UnknownRole();

    private static IResult Answer(TeamResult result) => result switch
    {
        TeamResult.Done done => Results.Ok(ToDto(done.Member)),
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

    private static IResult UnknownRole() => Results.Problem(
        $"Roles are {string.Join(", ", StaffClaims.RoleNames(AllRoles))}.",
        statusCode: StatusCodes.Status422UnprocessableEntity);

    private static TeamMemberDto ToDto(TeamMember m) => new(
        m.Id,
        m.Name,
        m.Phone,
        StaffClaims.RoleNames(m.Roles),
        m.Active,
        m.Pin.ToString(),
        m.ClaimableUntil,
        m.LockedUntil,
        m.LockedUntilPinCleared);
}
