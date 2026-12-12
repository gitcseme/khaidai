using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// The Orders list: the Orders whose Bill was paid on each calendar day, Bangladesh time, with how many and what they
/// came to at the top. Today also shows the Orders still in progress; Cleared Tables show as not paid. Owners pick
/// any range; Managers see today.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class OrdersListTests(KhaidaiApp app)
{
    [Fact]
    public async Task Todays_paid_Order_shows_with_its_Table_Bill_number_total_and_how_it_was_paid()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var tableId = await owner.TableId(star);
        await owner.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 2));
        await owner.RecordPayment(tableId, new PaymentRequest("Cash", 50_000)).Recorded();
        await owner.RecordPayment(tableId, new PaymentRequest("Card", 34_000)).Recorded();
        var paidAt = app.Clock.GetUtcNow();

        var list = await owner.OrdersList();

        Assert.Equal((app.Today, app.Today, 1, 84_000L), (list.From, list.To, list.Count, list.TotalPoisha));
        var row = Assert.Single(list.Orders);
        Assert.Equal(
            ("Paid", paidAt, "7", 1, 84_000L),
            (row.Status, row.CompletedAt, row.Table, row.BillNumber, row.TotalPoisha));
        Assert.Equal(["Cash", "Card"], row.PaymentMethods);
        Assert.Equal(84_000L, (await owner.OrderBill(row.OrderId)).Bill.TotalPoisha);
    }

    [Fact]
    public async Task Orders_fall_on_the_calendar_day_their_Bill_was_paid_Bangladesh_time()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var tableId = await owner.TableId(star);

        // 23:58 in Dhaka is 17:58 UTC: the same UTC day as 00:02, but the day before in Bangladesh.
        app.MoveClockTo(new TimeOnly(23, 58));
        await owner.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        await owner.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();
        app.Clock.Advance(TimeSpan.FromMinutes(4));
        await owner.Ordered(tableId, new LineRequest(star.Items["Borhani"], 1));
        await owner.RecordPayment(tableId, new PaymentRequest("Card", 8_000)).Recorded();
        var today = app.Today;
        var yesterday = today.AddDays(-1);

        var todays = await owner.OrdersList();
        var yesterdays = await owner.OrdersList(yesterday, yesterday);
        var both = await owner.OrdersList(yesterday, today);

        Assert.Equal([2], todays.Orders.Select(o => o.BillNumber));
        Assert.Equal([1], yesterdays.Orders.Select(o => o.BillNumber));
        Assert.Equal((yesterday, yesterday, 1, 42_000L), (yesterdays.From, yesterdays.To, yesterdays.Count, yesterdays.TotalPoisha));
        Assert.Equal((2, 50_000L), (both.Count, both.TotalPoisha));
        Assert.Equal([2, 1], both.Orders.Select(o => o.BillNumber));
    }

    [Fact]
    public async Task Today_lists_Orders_in_progress_Cleared_and_reopened_but_sums_only_the_paid()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var manager = await (await app.SignedInStaff(star, StaffRole.Manager)).SteppedUp();
        var tableId = await manager.TableId(star);

        await manager.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        await manager.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await manager.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 2));
        await manager.RecordPayment(tableId, new PaymentRequest("Card", 84_000)).Recorded();
        var reopenedId = (await manager.TableOrder(tableId)).LastPaidBill!.OrderId;
        (await manager.ReopenBill(reopenedId, "Paid by cash, not card")).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await manager.Ordered(tableId, new LineRequest(star.Items["Borhani"], 3));
        (await (await manager.SteppedUp()).ClearTable(tableId, "Walk-out")).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await manager.Ordered(tableId, new LineRequest(star.Items["Borhani"], 1));

        var list = await manager.OrdersList();

        Assert.Equal((1, 42_000L), (list.Count, list.TotalPoisha));
        Assert.Equal(
            [
                ("InProgress", (int?)null, 8_000L, false),
                ("Cleared", null, 24_000L, true),
                ("Reopened", 2, 84_000L, true),
                ("Paid", 1, 42_000L, true),
            ],
            list.Orders.Select(o => (o.Status, o.BillNumber, o.TotalPoisha, o.CompletedAt is not null)));
        Assert.Empty(list.Orders[0].PaymentMethods);
        Assert.Empty(list.Orders[2].PaymentMethods);
    }

    [Fact]
    public async Task Orders_in_progress_show_only_when_the_range_takes_in_today()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        await owner.Ordered(await owner.TableId(star), new LineRequest(star.Items["Kacchi Biryani"], 1));
        var yesterday = app.Today.AddDays(-1);

        Assert.Empty((await owner.OrdersList(yesterday, yesterday)).Orders);
        Assert.Equal(["InProgress"], (await owner.OrdersList(yesterday, app.Today)).Orders.Select(o => o.Status));
    }

    [Fact]
    public async Task A_Manager_sees_today_only()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var yesterday = app.Today.AddDays(-1);

        Assert.Equal(app.Today, (await manager.OrdersList(app.Today, app.Today)).From);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.OrdersListResponse(yesterday, yesterday)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.OrdersListResponse(yesterday, app.Today)).StatusCode);
    }

    [Fact]
    public async Task A_Manager_who_is_also_an_Owner_picks_any_range()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var both = await app.SignedInStaff(star, StaffRole.Manager, StaffRole.Owner);
        var yesterday = app.Today.AddDays(-1);

        Assert.Equal(HttpStatusCode.OK, (await both.OrdersListResponse(yesterday, yesterday)).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Kitchen_Waiters_and_Cashiers_have_no_Orders_list(StaffRole role)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.OrdersListResponse()).StatusCode);
    }

    [Fact]
    public async Task A_range_runs_forward_and_covers_at_most_366_days()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await owner.OrdersListResponse(app.Today, app.Today.AddDays(-1))).StatusCode);
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await owner.OrdersListResponse(app.Today.AddDays(-366), app.Today)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.OrdersListResponse(app.Today.AddDays(-365), app.Today)).StatusCode);
    }

    [Fact]
    public async Task No_Restaurant_sees_another_Restaurants_Orders()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var starOwner = await app.SignedInStaff(star, StaffRole.Owner);
        var starTable = await starOwner.TableId(star);
        await starOwner.Ordered(starTable, new LineRequest(star.Items["Kacchi Biryani"], 1));
        await starOwner.RecordPayment(starTable, new PaymentRequest("Cash", 42_000)).Recorded();
        var moonOwner = await app.SignedInStaff(moon, StaffRole.Owner);

        var moons = await moonOwner.OrdersList();

        Assert.Equal((0, 0L), (moons.Count, moons.TotalPoisha));
        Assert.Empty(moons.Orders);
    }
}
