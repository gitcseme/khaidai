using System.Net.Http.Json;
using Khaidai.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Khaidai.Api.Tests.Harness;

// ---- What a Manager is told: Rounds not Accepted in time, Waiter Calls nobody answered, and Idle Orders ----

/// <param name="LateRounds">Rounds still waiting for the Kitchen past the escalation time, oldest first.</param>
/// <param name="IdleOrders">Open Orders with no new Round for longer than the idle limit.</param>
/// <param name="LateWaiterCalls">Waiter Calls still ringing past the escalation time, oldest first.</param>
public sealed record AlertsDto(
    IReadOnlyList<LateRoundDto> LateRounds,
    IReadOnlyList<IdleOrderDto> IdleOrders,
    IReadOnlyList<LateWaiterCallDto> LateWaiterCalls);

/// <param name="By">The display name of the Guest who called.</param>
public sealed record LateWaiterCallDto(Guid Id, string Table, string By, DateTimeOffset CalledAt);

public sealed record LateRoundDto(Guid Id, Guid OrderId, string Table, string By, DateTimeOffset SentAt);

public sealed record IdleOrderDto(Guid Id, string Table, DateTimeOffset LastRoundAt);

public sealed record SettingsDto(int EscalationMinutes, int IdleLimitHours);

public static class ManagerWork
{
    public const string AlertsPath = "/api/staff/alerts";

    public const string SettingsPath = "/api/staff/settings";

    public static Task<HttpResponseMessage> AlertsResponse(this StaffDevice device) => device.Http.GetAsync(AlertsPath);

    public static async Task<AlertsDto> Alerts(this StaffDevice device)
    {
        var response = await device.AlertsResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<AlertsDto>())!;
    }

    public static Task<HttpResponseMessage> SettingsResponse(this StaffDevice device) => device.Http.GetAsync(SettingsPath);

    public static async Task<SettingsDto> Settings(this StaffDevice device)
    {
        var response = await device.SettingsResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<SettingsDto>())!;
    }

    public static Task<HttpResponseMessage> ChangeSettings(this StaffDevice device, int escalationMinutes, int idleLimitHours) =>
        device.Http.PutAsJsonAsync(SettingsPath, new SettingsDto(escalationMinutes, idleLimitHours));

    /// <summary>
    /// Runs every scheduled job once, as the worker would when they fall due, at the harness's clock: tests move the
    /// clock, then run the jobs, instead of waiting.
    /// </summary>
    public static async Task RunDueJobs(this KhaidaiApp app)
    {
        await using var scope = app.Services.CreateAsyncScope();

        foreach (var job in scope.ServiceProvider.GetServices<IScheduledJob>())
        {
            await job.Run(CancellationToken.None);
        }
    }

    /// <summary>Runs the scheduled job with this name once, and no other.</summary>
    public static async Task RunJob(this KhaidaiApp app, string name)
    {
        await using var scope = app.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == name).Run(CancellationToken.None);
    }

    /// <summary>The Alerts screen on a Manager's device: HTTP for state, SignalR for hints.</summary>
    public static Task<AlertsScreen> OpenAlertsScreen(this StaffDevice device, KhaidaiApp app) =>
        AlertsScreen.Open(app, device);
}

/// <summary>A Manager's Alerts screen, listening for its Restaurant's alert hints.</summary>
public sealed class AlertsScreen : LiveScreen
{
    private AlertsScreen()
    {
    }

    public static Task<AlertsScreen> Open(KhaidaiApp app, StaffDevice device) =>
        Watch(new AlertsScreen(), app, device, "WatchAlerts");
}
