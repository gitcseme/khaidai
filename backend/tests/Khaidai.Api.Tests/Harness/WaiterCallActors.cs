using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- Waiter Calls' API contract: what the phones at a Table see, and what Waiters, Cashiers and Managers answer ----

/// <summary>The Table's Waiter Call as every phone there sees it.</summary>
/// <param name="Status">"None", "Called" (open, waiting for Staff) or "Coming" (a Staff member tapped "Going").</param>
/// <param name="By">While Called, the display name of the Guest who called.</param>
/// <param name="Mine">While Called, whether this phone called: only it may cancel.</param>
/// <param name="CallAgainAt">While Coming, when a phone at the Table may call again.</param>
public sealed record WaiterCallDto(string Status, string? By, bool Mine, DateTimeOffset? CallAgainAt);

/// <summary>A Table's Waiter Call as the Staff screens that answer them see it.</summary>
/// <param name="By">The display name of the Guest who called.</param>
/// <param name="GoingBy">Once answered, the Staff member who tapped "Going"; null while it rings.</param>
public sealed record StaffWaiterCallDto(
    Guid Id,
    Guid TableId,
    string Table,
    string By,
    DateTimeOffset CalledAt,
    string? GoingBy,
    DateTimeOffset? GoingAt);

public static class WaiterCallWork
{
    public const string WaiterCallsPath = "/api/staff/waiter-calls";

    /// <summary>"Call Waiter" on a phone at the Table.</summary>
    public static Task<HttpResponseMessage> CallWaiter(this GuestPhone phone, string tableKey) =>
        phone.Http.PostAsync($"/api/tables/{tableKey}/waiter-call", null);

    public static Task<HttpResponseMessage> CancelWaiterCall(this GuestPhone phone, string tableKey) =>
        phone.Http.DeleteAsync($"/api/tables/{tableKey}/waiter-call");

    public static Task<HttpResponseMessage> WaiterCallResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/waiter-call");

    public static async Task<WaiterCallDto> WaiterCall(this GuestPhone phone, string tableKey)
    {
        var response = await phone.WaiterCallResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<WaiterCallDto>())!;
    }

    public static Task<HttpResponseMessage> WaiterCallsResponse(this StaffDevice device) =>
        device.Http.GetAsync(WaiterCallsPath);

    public static async Task<IReadOnlyList<StaffWaiterCallDto>> WaiterCalls(this StaffDevice device)
    {
        var response = await device.WaiterCallsResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<StaffWaiterCallDto>>())!;
    }

    /// <summary>"Going": the Staff member answers the call, and it is recorded against them.</summary>
    public static Task<HttpResponseMessage> Going(this StaffDevice device, Guid callId) =>
        device.Http.PostAsync($"{WaiterCallsPath}/{callId}/going", null);

    /// <summary>A device with a Staff member of the Restaurant signed in under <paramref name="name"/>.</summary>
    public static async Task<StaffDevice> SignedInStaffNamed(
        this KhaidaiApp app,
        SeededRestaurant restaurant,
        string name,
        params StaffRole[] roles)
    {
        var staff = await app.Staff(restaurant, name, KhaidaiApp.StaffPin, roles);
        var device = app.NewStaffDevice();
        (await device.SignIn(staff.Phone, KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();

        return device;
    }
}
