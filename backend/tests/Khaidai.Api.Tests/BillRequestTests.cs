using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// "Ask for the Bill" from any phone at the Table lights the Table up for Waiters, Cashiers and Managers, and every
/// phone shows that Staff are coming. Rounds can still be sent until the Bill is paid.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class BillRequestTests(KhaidaiApp app)
{
    [Fact]
    public async Task Asking_for_the_Bill_on_one_phone_shows_Staff_are_coming_on_every_phone()
    {
        var (star, asha) = await ATableThatOrdered();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        await using var rafisScreen = await rafi.OpenTableScreen(app, star.TableKey);

        var asked = await asha.AskForTheBill(star.TableKey);

        Assert.Equal(HttpStatusCode.NoContent, asked.StatusCode);
        Assert.Equal("table.order", await rafisScreen.NextHint());
        Assert.True((await asha.Bill(star.TableKey)).BillRequested);
        Assert.True((await rafi.Bill(star.TableKey)).BillRequested);
    }

    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task The_Table_lights_up_live_for_Waiters_Cashiers_and_Managers(StaffRole role)
    {
        var (star, asha) = await ATableThatOrdered();
        var staff = await app.SignedInStaff(star, role);
        await using var screen = await staff.OpenBillRequestsScreen(app);
        Assert.Empty(await staff.BillRequests());

        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();

        Assert.Equal("staff.bill-requests", await screen.NextHint());
        var request = Assert.Single(await staff.BillRequests());
        Assert.Equal(("7", app.Clock.GetUtcNow()), (request.Table, request.BillRequestedAt));
        Assert.Equal(await staff.TableId(star), request.TableId);
    }

    [Fact]
    public async Task Asking_again_keeps_the_first_request()
    {
        var (star, asha) = await ATableThatOrdered();
        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();
        var askedAt = app.Clock.GetUtcNow();
        app.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(HttpStatusCode.NoContent, (await asha.AskForTheBill(star.TableKey)).StatusCode);

        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        Assert.Equal(askedAt, Assert.Single(await waiter.BillRequests()).BillRequestedAt);
    }

    [Fact]
    public async Task The_Kitchen_isnt_asked_for_the_Bill()
    {
        var (star, asha) = await ATableThatOrdered();
        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.BillRequestsResponse()).StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(() => kitchen.OpenBillRequestsScreen(app));
    }

    [Fact]
    public async Task Rounds_can_still_be_sent_after_asking_for_the_Bill()
    {
        var (star, asha) = await ATableThatOrdered();
        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromSeconds(30)); // a phone sends at most 1 Round every 30 seconds

        var dessert = await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Firni"], 1));

        Assert.Equal(HttpStatusCode.Created, dessert.StatusCode);
        var bill = await asha.Bill(star.TableKey);
        Assert.Equal((43_000L, true), (bill.TotalPoisha, bill.BillRequested));
    }

    [Fact]
    public async Task There_is_no_Bill_to_ask_for_before_the_first_Round()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");

        var refused = await asha.AskForTheBill(star.TableKey);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("There is nothing to pay yet: send a Round first.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task Only_phones_that_entered_the_Table_Code_ask_for_the_Bill()
    {
        var (star, _) = await ATableThatOrdered();

        Assert.Equal(HttpStatusCode.Forbidden, (await app.NewGuestPhone().AskForTheBill(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task Another_Restaurants_Staff_dont_see_the_request()
    {
        var (star, asha) = await ATableThatOrdered();
        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();
        var other = await app.Arrange.Restaurant(("Dal", 9_000));

        Assert.Empty(await (await app.SignedInStaff(other, StaffRole.Waiter)).BillRequests());
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha)> ATableThatOrdered()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000), ("Firni", 8_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();

        return (star, asha);
    }
}
