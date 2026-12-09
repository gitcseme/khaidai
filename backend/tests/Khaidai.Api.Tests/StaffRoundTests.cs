using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Waiters, Cashiers and Managers send Rounds from the Staff app for Guests without a phone or data; the Table's
/// phones show them "by Staff", and the Kitchen gets them like any other.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class StaffRoundTests(KhaidaiApp app)
{
    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Staff_send_a_Round_for_the_Guests_and_every_phone_sees_it_by_Staff(StaffRole role)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await using var phone = await asha.OpenTableScreen(app, star.TableKey);
        var staff = await app.SignedInStaff(star, role);
        var tableId = await staff.TableId(star);
        var roundId = Guid.NewGuid();

        var sent = await staff.SendRoundForGuests(tableId, roundId, new LineRequest(star.Items["Kacchi Biryani"], 2, Note: "no onion"));

        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal("table.order", await phone.NextHint());
        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal((roundId, "", true, false, "WaitingForKitchen"), (round.Id, round.By, round.ByStaff, round.Mine, round.Status));
        Assert.Equal([("Kacchi Biryani", 2, "no onion")], round.Lines.Select(l => (l.Name.En, l.Quantity, l.Note)));

        var queued = Assert.Single(await (await app.SignedInStaff(star, StaffRole.Kitchen)).KitchenRounds());
        Assert.Equal((role == StaffRole.Owner ? "Karim" : "Rina", true), (queued.By, queued.ByStaff));
    }

    [Fact]
    public async Task A_Staff_Round_opens_the_Order_when_no_phone_has_ordered()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var tableId = await waiter.TableId(star);

        Assert.Empty((await waiter.TableOrder(tableId)).Rounds);

        await waiter.SendRoundForGuests(tableId, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));

        var order = await waiter.TableOrder(tableId);
        Assert.Equal("7", order.Table);
        var round = Assert.Single(order.Rounds);
        Assert.Equal(("Rina", true, "WaitingForKitchen"), (round.By, round.ByStaff, round.Status));
        Assert.Equal(["Kacchi Biryani"], round.Lines.Select(l => l.Name));
    }

    [Fact]
    public async Task A_Tables_Order_on_the_Staff_app_is_told_live_when_a_Round_arrives_or_changes()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        await using var screen = await TableOrderScreen.Open(app, waiter);
        var roundId = Guid.NewGuid();

        await asha.SendRound(star.TableKey, roundId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal("staff.table-orders", await screen.NextHint());

        await (await app.SignedInStaff(star, StaffRole.Kitchen)).Accept(roundId, 15);
        Assert.Equal("staff.table-orders", await screen.NextHint());
    }

    [Fact]
    public async Task Kitchen_doesnt_watch_the_Tables_Orders()
    {
        var star = await app.Arrange.Restaurant();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() => TableOrderScreen.Open(app, kitchen));
    }

    [Fact]
    public async Task Sending_the_same_Round_again_never_duplicates_it()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);
        var roundId = Guid.NewGuid();
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);

        Assert.Equal(HttpStatusCode.Created, (await cashier.SendRoundForGuests(tableId, roundId, line)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.SendRoundForGuests(tableId, roundId, line)).StatusCode);

        Assert.Single((await cashier.TableOrder(tableId)).Rounds);
    }

    [Fact]
    public async Task Staff_cant_send_what_Guests_cant_order_now()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"]);

        var refused = await waiter.SendRoundForGuests(
            await waiter.TableId(star),
            Guid.NewGuid(),
            new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("Kacchi Biryani is sold out today.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task Kitchen_doesnt_send_Rounds_for_Guests()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        var tableId = await kitchen.TableId(star);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await kitchen.SendRoundForGuests(tableId, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.TableOrderResponse(tableId)).StatusCode);
    }

    [Fact]
    public async Task Another_Restaurants_Table_is_not_found()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var starTable = await (await app.SignedInStaff(star, StaffRole.Waiter)).TableId(star);
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherWaiter = await app.SignedInStaff(other, StaffRole.Waiter);

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await otherWaiter.SendRoundForGuests(starTable, Guid.NewGuid(), new LineRequest(other.Items["Dal"], 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherWaiter.TableOrderResponse(starTable)).StatusCode);
    }
}
