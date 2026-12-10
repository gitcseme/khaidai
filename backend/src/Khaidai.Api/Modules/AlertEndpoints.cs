using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// Manager screens: the alerts the server raises (Rounds not Accepted in time, Waiter Calls nobody answered in time,
/// Idle Orders), and the settings that decide when it raises them.
/// </summary>
public static class AlertEndpoints
{
    /// <param name="LateRounds">Rounds still waiting for the Kitchen past the escalation time, oldest first.</param>
    /// <param name="IdleOrders">Open Orders with no new Round for longer than the idle limit.</param>
    /// <param name="LateWaiterCalls">Waiter Calls still ringing past the escalation time, oldest first.</param>
    public sealed record AlertsDto(
        IReadOnlyList<LateRoundDto> LateRounds,
        IReadOnlyList<IdleOrderDto> IdleOrders,
        IReadOnlyList<LateWaiterCallDto> LateWaiterCalls);

    /// <param name="By">The display name of the Guest who called.</param>
    public sealed record LateWaiterCallDto(Guid Id, string Table, string By, DateTimeOffset CalledAt);

    /// <param name="By">The display name of the Guest who sent it.</param>
    public sealed record LateRoundDto(Guid Id, Guid OrderId, string Table, string By, DateTimeOffset SentAt);

    /// <param name="LastRoundAt">When its last Round arrived.</param>
    public sealed record IdleOrderDto(Guid Id, string Table, DateTimeOffset LastRoundAt);

    /// <param name="EscalationMinutes">1 to 30: how long a Round may wait for the Kitchen before Managers are told.</param>
    /// <param name="IdleLimitHours">1 to 24: how long an Order may go without a new Round before it is flagged Idle.</param>
    public sealed record SettingsDto(int EscalationMinutes, int IdleLimitHours);

    public static void MapAlerts(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var staff = app.MapStaffGroup("/api/staff");

        staff.MapGet("/alerts", async (ManagerAlerts alerts) => ToDto(await alerts.View()))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        staff.MapGet("/settings", async (RestaurantSettings settings) => ToDto(await settings.Get()))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        staff.MapPut("/settings", async (SettingsDto request, RestaurantSettings settings) =>
                await settings.Change(new TimeLimits(request.EscalationMinutes, request.IdleLimitHours))
                    .Answer(s => Results.Ok(ToDto(s))))
            .RequirePermission(StaffPermission.RunTheRestaurant);
    }

    private static AlertsDto ToDto(AlertsView view) => new(
        view.LateRounds.Select(r => new LateRoundDto(r.Id, r.OrderId, r.Table, r.By, r.SentAt)).ToList(),
        view.IdleOrders.Select(o => new IdleOrderDto(o.Id, o.Table, o.LastRoundAt)).ToList(),
        view.LateWaiterCalls.Select(c => new LateWaiterCallDto(c.Id, c.Table, c.By, c.CalledAt)).ToList());

    private static SettingsDto ToDto(TimeLimits settings) => new(settings.EscalationMinutes, settings.IdleLimitHours);
}
