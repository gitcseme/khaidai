using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Nothing waits unnoticed: the server raises a Round the Kitchen hasn't Accepted within the escalation time on
/// Manager screens, and flags Orders with no new Round for longer than the idle limit. Tests move the clock and run
/// the due jobs.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class EscalationAndIdleOrderTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Round_not_Accepted_within_3_minutes_is_raised_on_Manager_screens()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        app.Clock.Advance(TimeSpan.FromMinutes(3) - TimeSpan.FromSeconds(1));
        await app.RunDueJobs();
        Assert.Empty((await manager.Alerts()).LateRounds);

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.RunDueJobs();

        var late = Assert.Single((await manager.Alerts()).LateRounds);
        Assert.Equal((roundId, "7", "Asha"), (late.Id, late.Table, late.By));
    }

    [Fact]
    public async Task Manager_screens_are_told_live_when_a_Round_is_raised_and_when_the_Kitchen_Accepts_it()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await using var screen = await manager.OpenAlertsScreen(app);

        app.Clock.Advance(TimeSpan.FromMinutes(3));
        await app.RunDueJobs();
        Assert.Equal("manager.alerts", await screen.NextHint());

        await (await app.SignedInStaff(star, StaffRole.Kitchen)).Accept(roundId, etaMinutes: 15);
        Assert.Equal("manager.alerts", await screen.NextHint());
    }

    [Fact]
    public async Task Accepting_a_raised_Round_takes_it_off_Manager_screens()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        app.Clock.Advance(TimeSpan.FromMinutes(4));
        await app.RunDueJobs();
        Assert.Single((await manager.Alerts()).LateRounds);

        (await (await app.SignedInStaff(star, StaffRole.Kitchen)).Accept(roundId, etaMinutes: 15)).EnsureSuccessStatusCode();

        Assert.Empty((await manager.Alerts()).LateRounds);
    }

    [Fact]
    public async Task A_Round_Accepted_in_time_is_never_raised()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        app.Clock.Advance(TimeSpan.FromMinutes(2));
        (await (await app.SignedInStaff(star, StaffRole.Kitchen)).Accept(roundId, etaMinutes: 15)).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromMinutes(10));
        await app.RunDueJobs();

        Assert.Empty((await manager.Alerts()).LateRounds);
    }

    [Fact]
    public async Task A_Voided_Round_is_never_raised()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        (await manager.StepUp(KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();
        (await manager.VoidRound(roundId, "MistakenOrPrank")).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromMinutes(10));
        await app.RunDueJobs();

        Assert.Empty((await manager.Alerts()).LateRounds);
    }

    [Fact]
    public async Task Only_Managers_and_Owners_see_the_alerts_and_change_the_settings()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));

        foreach (var role in new[] { StaffRole.Kitchen, StaffRole.Waiter, StaffRole.Cashier })
        {
            var staff = await app.SignedInStaff(star, role);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.AlertsResponse()).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.SettingsResponse()).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.ChangeSettings(5, 2)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await (await app.SignedInStaff(star, StaffRole.Owner)).AlertsResponse()).StatusCode);
    }

    [Fact]
    public async Task A_Manager_never_sees_another_Restaurants_late_Rounds()
    {
        await ARoundWaitingForKitchen();
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherManager = await app.SignedInStaff(other, StaffRole.Manager);

        app.Clock.Advance(TimeSpan.FromMinutes(5));
        await app.RunDueJobs();

        Assert.Empty((await otherManager.Alerts()).LateRounds);
    }

    [Fact]
    public async Task An_Order_with_no_new_Round_for_3_hours_is_flagged_Idle_and_stays_open()
    {
        var (star, asha, firstRound) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var orderId = Assert.Single(await manager.KitchenRounds(), r => r.Id == firstRound).OrderId;
        var sentAt = app.Clock.GetUtcNow();

        app.Clock.Advance(TimeSpan.FromHours(3) - TimeSpan.FromSeconds(1));
        await app.RunDueJobs();
        Assert.Empty((await manager.Alerts()).IdleOrders);

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.RunDueJobs();

        var idle = Assert.Single((await manager.Alerts()).IdleOrders);
        Assert.Equal((orderId, "7", sentAt), (idle.Id, idle.Table, idle.LastRoundAt));

        // Never closed: hours later the Table still sees its Order, and a new Round joins it.
        app.Clock.Advance(TimeSpan.FromHours(10));
        await app.RunDueJobs();
        Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);

        var next = await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(orderId, (await next.Content.ReadFromJsonAsync<RoundSent>())!.OrderId);
    }

    [Fact]
    public async Task A_new_Round_clears_the_Idle_flag()
    {
        var (star, asha, _) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        app.Clock.Advance(TimeSpan.FromHours(4));
        await app.RunDueJobs();
        Assert.Single((await manager.Alerts()).IdleOrders);
        await using var screen = await manager.OpenAlertsScreen(app);

        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();

        Assert.Equal("manager.alerts", await screen.NextHint());
        Assert.Empty((await manager.Alerts()).IdleOrders);

        // The idle limit counts from the new Round.
        app.Clock.Advance(TimeSpan.FromHours(2));
        await app.RunDueJobs();
        Assert.Empty((await manager.Alerts()).IdleOrders);
    }

    [Fact]
    public async Task A_Restaurant_starts_with_3_minutes_to_escalate_and_3_hours_to_Idle()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));

        Assert.Equal(new SettingsDto(3, 3), await (await app.SignedInStaff(star, StaffRole.Manager)).Settings());
    }

    [Fact]
    public async Task A_Manager_changes_the_escalation_time_and_the_idle_limit()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var changed = await manager.ChangeSettings(escalationMinutes: 5, idleLimitHours: 1);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(new SettingsDto(5, 1), await manager.Settings());

        app.Clock.Advance(TimeSpan.FromMinutes(4));
        await app.RunDueJobs();
        Assert.Empty((await manager.Alerts()).LateRounds);

        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await app.RunDueJobs();
        Assert.Equal(roundId, Assert.Single((await manager.Alerts()).LateRounds).Id);

        app.Clock.Advance(TimeSpan.FromMinutes(55));
        await app.RunDueJobs();
        Assert.Single((await manager.Alerts()).IdleOrders);
    }

    [Fact]
    public async Task A_longer_limit_takes_off_what_it_no_longer_covers()
    {
        var (star, _, _) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        (await manager.ChangeSettings(escalationMinutes: 1, idleLimitHours: 1)).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromHours(1));
        await app.RunDueJobs();
        var raised = await manager.Alerts();
        Assert.Equal((1, 1), (raised.LateRounds.Count, raised.IdleOrders.Count));

        (await manager.ChangeSettings(escalationMinutes: 3, idleLimitHours: 2)).EnsureSuccessStatusCode();

        // The Round has waited an hour, past any escalation time; the Order hasn't been idle for 2 hours yet.
        var now = await manager.Alerts();
        Assert.Equal((1, 0), (now.LateRounds.Count, now.IdleOrders.Count));

        app.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Single((await manager.Alerts()).IdleOrders);
    }

    [Theory]
    [InlineData(0, 3, "The escalation time is 1 to 30 minutes.")]
    [InlineData(31, 3, "The escalation time is 1 to 30 minutes.")]
    [InlineData(3, 0, "The idle limit is 1 to 24 hours.")]
    [InlineData(3, 25, "The idle limit is 1 to 24 hours.")]
    public async Task The_settings_stay_within_their_limits(int escalationMinutes, int idleLimitHours, string why)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var refused = await manager.ChangeSettings(escalationMinutes, idleLimitHours);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(why, await refused.ProblemDetail());
        Assert.Equal(new SettingsDto(3, 3), await manager.Settings());
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, Guid RoundId)> ARoundWaitingForKitchen()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var roundId = Guid.NewGuid();
        (await asha.SendRound(star.TableKey, roundId, new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();

        return (star, asha, roundId);
    }
}
