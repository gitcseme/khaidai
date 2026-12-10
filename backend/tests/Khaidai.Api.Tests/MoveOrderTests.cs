using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Cashier or Manager moves a Table's open Order to a free Table when the group changes seats: the Guests' phones
/// follow it, and the Table they left starts a new visit with a new Table Code.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MoveOrderTests(KhaidaiApp app)
{
    [Fact]
    public async Task The_phones_follow_the_Order_to_its_new_Table()
    {
        var (star, asha, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        await using var ashasScreen = await asha.OpenTableScreen(app, star.TableKey);
        var orderId = await cashier.OpenOrderId(tableId);

        var moved = await cashier.MoveOrder(tableId, patio.Id);

        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        Assert.Equal("table.order", await ashasScreen.NextHint());
        Assert.Equal(new JoinedDto(false, null, MovedTo: patio.Key), await asha.Joined(star.TableKey));
        Assert.Equal(new JoinedDto(true, "Asha"), await asha.Joined(patio.Key));
        Assert.Single((await asha.TableOrder(patio.Key)).Rounds);
        Assert.Equal(42_000L, (await asha.Bill(patio.Key)).TotalPoisha);

        var atPatio = await cashier.TableOrder(patio.Id);
        Assert.Equal(orderId, atPatio.OrderId);
        Assert.Single(atPatio.Rounds);
        Assert.Null((await cashier.TableOrder(tableId)).OrderId);

        // The live link moved too: a Round sent at the new Table reaches the phone watching since before the move.
        app.Clock.Advance(TimeSpan.FromSeconds(30)); // a phone sends at most 1 Round every 30 seconds
        (await asha.SendRound(patio.Key, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        Assert.Equal("table.order", await ashasScreen.NextHint());
    }

    [Fact]
    public async Task The_Table_left_behind_gets_a_new_Table_Code_and_a_fresh_visit()
    {
        var (star, asha, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        var oldCode = await app.TableCode(star);

        (await cashier.MoveOrder(tableId, patio.Id)).EnsureSuccessStatusCode();

        var newCode = await app.TableCode(star);
        Assert.NotEqual(oldCode, newCode);
        var next = await app.SeatedGuestPhone(star, "Nadia");
        Assert.Empty((await next.TableOrder(star.TableKey)).Rounds);
        Assert.Empty((await next.Bill(star.TableKey)).Lines);
        Assert.Equal(new JoinedDto(true, "Asha"), await asha.Joined(patio.Key));
    }

    [Fact]
    public async Task Paid_at_its_new_Table_every_phone_keeps_the_paid_Bill_there()
    {
        var (_, asha, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        (await cashier.MoveOrder(tableId, patio.Id)).EnsureSuccessStatusCode();

        await cashier.RecordPayment(patio.Id, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal(42_000L, (await asha.PaidBill(patio.Key)).TotalPoisha);
    }

    [Fact]
    public async Task An_Order_moves_only_to_a_free_Table()
    {
        var (star, _, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        await cashier.Ordered(patio.Id, new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.Conflict, (await cashier.MoveOrder(tableId, patio.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.MoveOrder(tableId, tableId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.MoveOrder(tableId, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task A_Table_where_Guests_joined_but_sent_nothing_yet_is_not_free()
    {
        var (star, _, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        var nadia = app.NewGuestPhone();
        (await nadia.EnterTableCode(patio.Key, patio.Code, "Nadia")).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Conflict, (await cashier.MoveOrder(tableId, patio.Id)).StatusCode);
        Assert.True(await nadia.IsJoined(patio.Key));
    }

    [Fact]
    public async Task A_Table_with_no_open_Order_has_nothing_to_move()
    {
        var (_, _, cashier, tableId, patio) = await ATableThatOrderedAndAFreePatio();

        Assert.Equal(HttpStatusCode.Conflict, (await cashier.MoveOrder(patio.Id, tableId)).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Kitchen)]
    public async Task Waiters_and_Kitchen_do_not_move_Orders(StaffRole role)
    {
        var (star, _, _, tableId, patio) = await ATableThatOrderedAndAFreePatio();
        var other = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.MoveOrder(tableId, patio.Id)).StatusCode);
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, StaffDevice Cashier, Guid TableId, TableDto Patio)>
        ATableThatOrderedAndAFreePatio()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var patio = await (await app.SignedInStaff(star, StaffRole.Owner)).AddedTable("Patio 2");
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);

        return (star, asha, cashier, await cashier.TableId(star), patio);
    }
}
