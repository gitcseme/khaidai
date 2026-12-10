using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Cashier or Manager removes a stranger's phone from a Table's Order, with a reason and the PIN again: it can no
/// longer see or order to the Table, and it can't rejoin that Order, even with the Table Code.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class RemovePhoneTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_removed_phone_is_unlinked_and_cannot_rejoin_the_Order()
    {
        var (star, asha, stranger, cashier, tableId) = await ATableWithAStranger();
        await using var strangersScreen = await stranger.OpenTableScreen(app, star.TableKey);
        var phones = await cashier.JoinedPhones(tableId);
        Assert.Equal(["Asha", "Stranger"], phones.Select(p => p.Name));

        var removed = await (await cashier.SteppedUp())
            .RemovePhone(tableId, phones.Single(p => p.Name == "Stranger").Id, "Not seated here");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal("table.order", await strangersScreen.NextHint());
        Assert.Equal(new JoinedDto(false, null, Removed: true), await stranger.Joined(star.TableKey));
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.TableOrderResponse(star.TableKey)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await stranger.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
                .StatusCode);

        var rejoin = await stranger.EnterTableCode(star.TableKey, await app.TableCode(star), "Stranger");
        Assert.Equal(HttpStatusCode.Forbidden, rejoin.StatusCode);
        Assert.Equal("Staff removed this phone from the Table's Order.", await rejoin.ProblemDetail());

        Assert.Empty((await asha.TableOrder(star.TableKey)).Carts);
        Assert.Equal(["Asha"], (await cashier.JoinedPhones(tableId)).Select(p => p.Name));
    }

    [Fact]
    public async Task Once_the_Order_closes_the_phone_may_join_the_Table_next_visit()
    {
        var (star, _, stranger, cashier, tableId) = await ATableWithAStranger();
        var strangerId = (await cashier.JoinedPhones(tableId)).Single(p => p.Name == "Stranger").Id;
        (await (await cashier.SteppedUp()).RemovePhone(tableId, strangerId, "Not seated here"))
            .EnsureSuccessStatusCode();

        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        (await stranger.EnterTableCode(star.TableKey, await app.TableCode(star), "Stranger")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Removing_a_phone_needs_the_PIN_again_and_a_reason()
    {
        var (_, _, _, cashier, tableId) = await ATableWithAStranger();
        var strangerId = (await cashier.JoinedPhones(tableId)).Single(p => p.Name == "Stranger").Id;

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await cashier.RemovePhone(tableId, strangerId, "Not seated here")).StatusCode);
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await (await cashier.SteppedUp()).RemovePhone(tableId, strangerId, " ")).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Kitchen)]
    public async Task Waiters_and_Kitchen_do_not_remove_phones(StaffRole role)
    {
        var (star, _, _, cashier, tableId) = await ATableWithAStranger();
        var strangerId = (await cashier.JoinedPhones(tableId)).Single(p => p.Name == "Stranger").Id;
        var other = await (await app.SignedInStaff(star, role)).SteppedUp();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.JoinedPhonesResponse(tableId)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.RemovePhone(tableId, strangerId, "Not seated here")).StatusCode);
    }

    [Fact]
    public async Task A_phone_of_another_Table_is_not_found_there()
    {
        var (star, _, _, cashier, tableId) = await ATableWithAStranger();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var patio = await owner.AddedTable("Patio 2");
        var strangerId = (await cashier.JoinedPhones(tableId)).Single(p => p.Name == "Stranger").Id;

        var refused = await (await cashier.SteppedUp()).RemovePhone(patio.Id, strangerId, "Not seated here");

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, GuestPhone Stranger, StaffDevice Cashier, Guid TableId)>
        ATableWithAStranger()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var stranger = await app.SeatedGuestPhone(star, "Stranger");
        (await stranger.PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 5)))
            .EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);

        return (star, asha, stranger, cashier, await cashier.TableId(star));
    }
}
