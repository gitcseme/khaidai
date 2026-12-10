using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// "Call Waiter": one tap on any joined phone, and the Table lights up with a bell on Waiter, Cashier and Manager
/// screens until someone taps "Going". Every phone at the Table sees who called, then that a waiter is coming.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class WaiterCallTests(KhaidaiApp app)
{
    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task A_call_lights_the_Table_up_live_for_Waiters_Cashiers_and_Managers(StaffRole role)
    {
        var (star, asha) = await AJoinedTable();
        var staff = await app.SignedInStaff(star, role);
        await using var screen = await staff.OpenBillRequestsScreen(app);
        Assert.Empty(await staff.WaiterCalls());

        Assert.Equal(HttpStatusCode.NoContent, (await asha.CallWaiter(star.TableKey)).StatusCode);

        Assert.Equal("staff.waiter-calls", await screen.NextHint());
        var call = Assert.Single(await staff.WaiterCalls());
        Assert.Equal(
            (await staff.TableId(star), "7", "Asha", app.Clock.GetUtcNow(), (string?)null),
            (call.TableId, call.Table, call.By, call.CalledAt, call.GoingBy));
    }

    [Fact]
    public async Task Every_phone_at_the_Table_sees_who_called_then_that_a_waiter_is_coming()
    {
        var (star, asha) = await AJoinedTable();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        await using var rafisScreen = await rafi.OpenTableScreen(app, star.TableKey);
        Assert.Equal(new WaiterCallDto("None", null, false, null), await rafi.WaiterCall(star.TableKey));

        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();

        Assert.Equal("table.order", await rafisScreen.NextHint());
        Assert.Equal(new WaiterCallDto("Called", "Asha", false, null), await rafi.WaiterCall(star.TableKey));
        Assert.Equal(new WaiterCallDto("Called", "Asha", true, null), await asha.WaiterCall(star.TableKey));

        var waiter = await app.SignedInStaffNamed(star, "Rahim", StaffRole.Waiter);
        (await waiter.Going(Assert.Single(await waiter.WaiterCalls()).Id)).EnsureSuccessStatusCode();

        // No Staff name reaches the phones.
        Assert.Equal("table.order", await rafisScreen.NextHint());
        var coming = new WaiterCallDto("Coming", null, false, app.Clock.GetUtcNow().AddMinutes(1));
        Assert.Equal(coming, await rafi.WaiterCall(star.TableKey));
        Assert.Equal(coming, await asha.WaiterCall(star.TableKey));
    }

    [Fact]
    public async Task Going_stops_the_ringing_and_is_recorded_against_the_Staff_member()
    {
        var (star, asha) = await AJoinedTable();
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var rahim = await app.SignedInStaffNamed(star, "Rahim", StaffRole.Waiter);
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        await using var cashiersScreen = await cashier.OpenBillRequestsScreen(app);
        var callId = Assert.Single(await rahim.WaiterCalls()).Id;
        app.Clock.Advance(TimeSpan.FromSeconds(40));

        Assert.Equal(HttpStatusCode.NoContent, (await rahim.Going(callId)).StatusCode);

        Assert.Equal("staff.waiter-calls", await cashiersScreen.NextHint());
        var answered = Assert.Single(await cashier.WaiterCalls());
        Assert.Equal(("Rahim", app.Clock.GetUtcNow()), (answered.GoingBy, answered.GoingAt));

        // A second "Going" finds someone is on the way already.
        var again = await cashier.Going(callId);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Rahim is going already.", await again.ProblemDetail());

        // The answer shows for a minute, so the team sees who took it; then the Table goes dark.
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(await cashier.WaiterCalls());
    }

    [Fact]
    public async Task A_second_tap_while_a_call_is_open_keeps_the_one_call()
    {
        var (star, asha) = await AJoinedTable();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var calledAt = app.Clock.GetUtcNow();
        app.Clock.Advance(TimeSpan.FromSeconds(20));

        Assert.Equal(HttpStatusCode.NoContent, (await asha.CallWaiter(star.TableKey)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await rafi.CallWaiter(star.TableKey)).StatusCode);

        var call = Assert.Single(await (await app.SignedInStaff(star, StaffRole.Waiter)).WaiterCalls());
        Assert.Equal(("Asha", calledAt), (call.By, call.CalledAt));
        Assert.Equal(new WaiterCallDto("Called", "Asha", false, null), await rafi.WaiterCall(star.TableKey));
    }

    [Fact]
    public async Task A_phone_can_call_again_1_minute_after_the_last_call_was_answered()
    {
        var (star, asha) = await AJoinedTable();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        (await waiter.Going(Assert.Single(await waiter.WaiterCalls()).Id)).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromSeconds(1));
        var tooSoon = await rafi.CallWaiter(star.TableKey);
        Assert.Equal(HttpStatusCode.Conflict, tooSoon.StatusCode);
        Assert.Equal(
            "A waiter is coming. You can call again a minute after Staff answered.",
            await tooSoon.ProblemDetail());

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(new WaiterCallDto("None", null, false, null), await rafi.WaiterCall(star.TableKey));
        Assert.Equal(HttpStatusCode.NoContent, (await rafi.CallWaiter(star.TableKey)).StatusCode);
        Assert.Equal("Rafi", Assert.Single(await waiter.WaiterCalls()).By);
    }

    [Fact]
    public async Task The_caller_can_cancel_and_the_Table_goes_dark()
    {
        var (star, asha) = await AJoinedTable();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var callId = Assert.Single(await waiter.WaiterCalls()).Id;
        await using var screen = await waiter.OpenBillRequestsScreen(app);

        var notRafis = await rafi.CancelWaiterCall(star.TableKey);
        Assert.Equal(HttpStatusCode.Forbidden, notRafis.StatusCode);
        Assert.Equal("Only the Guest who called can cancel the call.", await notRafis.ProblemDetail());

        Assert.Equal(HttpStatusCode.NoContent, (await asha.CancelWaiterCall(star.TableKey)).StatusCode);

        Assert.Equal("staff.waiter-calls", await screen.NextHint());
        Assert.Empty(await waiter.WaiterCalls());
        Assert.Equal(new WaiterCallDto("None", null, false, null), await rafi.WaiterCall(star.TableKey));
        var going = await waiter.Going(callId);
        Assert.Equal(HttpStatusCode.Conflict, going.StatusCode);
        Assert.Equal("The Guest cancelled the call.", await going.ProblemDetail());

        // A mistaken tap undone costs nothing: the Table can call at once.
        Assert.Equal(HttpStatusCode.NoContent, (await rafi.CallWaiter(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task There_is_no_call_to_cancel_once_a_waiter_is_coming()
    {
        var (star, asha) = await AJoinedTable();
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        (await waiter.Going(Assert.Single(await waiter.WaiterCalls()).Id)).EnsureSuccessStatusCode();

        var refused = await asha.CancelWaiterCall(star.TableKey);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("There is no Waiter Call to cancel.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task Only_phones_that_entered_the_Table_Code_call_a_waiter()
    {
        var (star, _) = await AJoinedTable();
        var stranger = app.NewGuestPhone();

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.CallWaiter(star.TableKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.WaiterCallResponse(star.TableKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.CancelWaiterCall(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task The_Kitchen_isnt_called()
    {
        var (star, asha) = await AJoinedTable();
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var callId = Assert.Single(await (await app.SignedInStaff(star, StaffRole.Waiter)).WaiterCalls()).Id;
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.WaiterCallsResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.Going(callId)).StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(() => kitchen.OpenBillRequestsScreen(app));
    }

    [Fact]
    public async Task Another_Restaurants_Staff_neither_see_nor_answer_the_call()
    {
        var (star, asha) = await AJoinedTable();
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var callId = Assert.Single(await (await app.SignedInStaff(star, StaffRole.Waiter)).WaiterCalls()).Id;
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherWaiter = await app.SignedInStaff(other, StaffRole.Waiter);

        Assert.Empty(await otherWaiter.WaiterCalls());
        Assert.Equal(HttpStatusCode.NotFound, (await otherWaiter.Going(callId)).StatusCode);
    }

    [Fact]
    public async Task An_open_call_closes_when_the_Bill_is_paid()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var callId = Assert.Single(await cashier.WaiterCalls()).Id;
        await using var screen = await cashier.OpenBillRequestsScreen(app);

        (await cashier.RecordPayment(await cashier.TableId(star), new PaymentRequest("Cash", 35_000)))
            .EnsureSuccessStatusCode();

        Assert.NotNull(await screen.NextHint());
        Assert.Empty(await cashier.WaiterCalls());
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.Going(callId)).StatusCode);

        // The next Guests at the Table start with no call.
        var next = await app.SeatedGuestPhone(star, "Nila");
        Assert.Equal(new WaiterCallDto("None", null, false, null), await next.WaiterCall(star.TableKey));
    }

    [Fact]
    public async Task An_open_call_closes_when_a_Manager_clears_the_Table()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var tableId = await manager.TableId(star);
        (await (await manager.SteppedUp()).ClearTable(tableId, "Walk-out")).EnsureSuccessStatusCode();

        Assert.Empty(await manager.WaiterCalls());
    }

    [Fact]
    public async Task An_open_call_follows_its_Order_to_another_Table()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        var patio = await (await app.SignedInStaff(star, StaffRole.Owner)).AddedTable("Patio 2");
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);

        (await cashier.MoveOrder(await cashier.TableId(star), patio.Id)).EnsureSuccessStatusCode();

        var call = Assert.Single(await cashier.WaiterCalls());
        Assert.Equal((patio.Id, "Patio 2", "Asha"), (call.TableId, call.Table, call.By));
        Assert.Equal(new WaiterCallDto("Called", "Asha", true, null), await asha.WaiterCall(patio.Key));
    }

    [Fact]
    public async Task A_call_nobody_answers_within_3_minutes_is_raised_on_Manager_screens()
    {
        var (star, asha) = await AJoinedTable();
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var calledAt = app.Clock.GetUtcNow();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await using var alerts = await manager.OpenAlertsScreen(app);

        app.Clock.Advance(TimeSpan.FromMinutes(3) - TimeSpan.FromSeconds(1));
        await app.RunDueJobs();
        Assert.Empty((await manager.Alerts()).LateWaiterCalls);

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await app.RunDueJobs();

        Assert.Equal("manager.alerts", await alerts.NextHint());
        var late = Assert.Single((await manager.Alerts()).LateWaiterCalls);
        Assert.Equal((await CallId(star), "7", "Asha", calledAt), (late.Id, late.Table, late.By, late.CalledAt));

        // "Going" takes it off again, and tells the Manager screens.
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        (await waiter.Going(late.Id)).EnsureSuccessStatusCode();
        Assert.Equal("manager.alerts", await alerts.NextHint());
        Assert.Empty((await manager.Alerts()).LateWaiterCalls);
    }

    [Fact]
    public async Task A_call_answered_or_cancelled_in_time_is_never_raised()
    {
        var (star, asha) = await AJoinedTable();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(2));
        (await manager.Going(await CallId(star))).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        (await asha.CancelWaiterCall(star.TableKey)).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromMinutes(10));
        await app.RunDueJobs();

        Assert.Empty((await manager.Alerts()).LateWaiterCalls);
    }

    [Fact]
    public async Task A_raised_call_leaves_Manager_screens_when_the_Order_closes()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        app.Clock.Advance(TimeSpan.FromMinutes(5));
        await app.RunDueJobs();
        Assert.Single((await manager.Alerts()).LateWaiterCalls);

        var tableId = await manager.TableId(star);
        (await (await manager.SteppedUp()).ClearTable(tableId, "Walk-out")).EnsureSuccessStatusCode();

        Assert.Empty((await manager.Alerts()).LateWaiterCalls);
    }

    [Fact]
    public async Task A_Manager_never_sees_another_Restaurants_late_calls()
    {
        var (star, asha) = await AJoinedTable();
        (await asha.CallWaiter(star.TableKey)).EnsureSuccessStatusCode();
        var otherManager = await app.SignedInStaff(await app.Arrange.Restaurant(("Dal", 9_000)), StaffRole.Manager);

        app.Clock.Advance(TimeSpan.FromMinutes(5));
        await app.RunDueJobs();

        Assert.Empty((await otherManager.Alerts()).LateWaiterCalls);
        Assert.Single((await (await app.SignedInStaff(star, StaffRole.Manager)).Alerts()).LateWaiterCalls);
    }

    private async Task<Guid> CallId(SeededRestaurant star) =>
        Assert.Single(await (await app.SignedInStaff(star, StaffRole.Waiter)).WaiterCalls()).Id;

    private async Task SendARound(SeededRestaurant star, GuestPhone phone) =>
        (await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
        .EnsureSuccessStatusCode();

    private async Task<(SeededRestaurant Star, GuestPhone Asha)> AJoinedTable()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));

        return (star, await app.SeatedGuestPhone(star, "Asha"));
    }
}
