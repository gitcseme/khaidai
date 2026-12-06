using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Team screen's API contract: Managers and Owners run their Restaurant's Staff ----

public sealed record AddStaffRequest(string Name, string Phone, IReadOnlyList<string> Roles);

public sealed record RolesRequest(IReadOnlyList<string> Roles);

/// <param name="Pin">"Chosen", "Waiting" (to be chosen until <paramref name="ClaimableUntil"/>) or "Expired".</param>
/// <param name="LockedUntil">Locked out after wrong PINs until then, if it hasn't passed.</param>
/// <param name="LockedUntilPinCleared">Locked out after 3 lockouts in a row, until someone clears the PIN.</param>
/// <param name="CanManage">Whether whoever is looking at the Team may manage this Staff member.</param>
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

/// <summary>The Team screen of the Staff app, on a device where a Manager or Owner is signed in.</summary>
public static class TeamScreen
{
    public const string TeamPath = "/api/staff/team";

    public static Task<HttpResponseMessage> TeamResponse(this StaffDevice device) => device.Http.GetAsync(TeamPath);

    public static async Task<IReadOnlyList<TeamMemberDto>> Team(this StaffDevice device)
    {
        var response = await device.TeamResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<TeamMemberDto>>())!;
    }

    public static async Task<TeamMemberDto> Member(this StaffDevice device, Guid id) =>
        (await device.Team()).Single(m => m.Id == id);

    public static Task<HttpResponseMessage> AddStaff(
        this StaffDevice device,
        string name,
        string phone,
        params StaffRole[] roles) =>
        device.Http.PostAsJsonAsync(TeamPath, new AddStaffRequest(name, phone, Names(roles)));

    /// <summary>Adds a Staff member and returns them as the Team screen shows them.</summary>
    public static async Task<TeamMemberDto> AddedStaff(
        this StaffDevice device,
        string name,
        string phone,
        params StaffRole[] roles)
    {
        var response = await device.AddStaff(name, phone, roles);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<TeamMemberDto>())!;
    }

    public static Task<HttpResponseMessage> ChangeRoles(this StaffDevice device, Guid id, params StaffRole[] roles) =>
        device.Http.PutAsJsonAsync($"{TeamPath}/{id}/roles", new RolesRequest(Names(roles)));

    public static Task<HttpResponseMessage> ClearPin(this StaffDevice device, Guid id) =>
        device.Http.PostAsync($"{TeamPath}/{id}/clear-pin", null);

    public static Task<HttpResponseMessage> Deactivate(this StaffDevice device, Guid id) =>
        device.Http.PostAsync($"{TeamPath}/{id}/deactivate", null);

    public static Task<HttpResponseMessage> Reactivate(this StaffDevice device, Guid id) =>
        device.Http.PostAsync($"{TeamPath}/{id}/reactivate", null);

    private static string[] Names(StaffRole[] roles) => roles.Select(r => r.ToString()).ToArray();
}
