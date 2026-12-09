using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Staff Void items before the Bill is paid, with a reason from the fixed list and the PIN again: the item stays on
/// every phone, crossed out as removed by Staff, and no longer counts toward the Bill.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class ItemVoidTests(KhaidaiApp app)
{
    private const string Pin = "4821";

    [Fact]
    public async Task Kitchen_Voids_an_item_with_a_reason_and_its_PIN_and_every_phone_sees_it_crossed_out()
    {
        var (star, asha, roundId) = await ARoundOfKacchiAndBorhani();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        await using var table = await rafi.OpenTableScreen(app, star.TableKey);
        var kitchen = await StaffWith(star, StaffRole.Kitchen);
        var borhani = (await kitchen.KitchenRounds()).Single().Lines.Single(l => l.Name == "Borhani");

        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.VoidItem(roundId, borhani.Id, "GuestChangedMind")).StatusCode);

        (await kitchen.StepUp(Pin)).EnsureSuccessStatusCode();
        var voided = await kitchen.VoidItem(roundId, borhani.Id, "GuestChangedMind");

        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        Assert.Equal("table.order", await table.NextHint());
        foreach (var phone in new[] { asha, rafi })
        {
            var round = Assert.Single((await phone.TableOrder(star.TableKey)).Rounds);
            Assert.Equal(
                [("Kacchi Biryani", false), ("Borhani", true)],
                round.Lines.Select(l => (l.Name.En, l.Voided)));
            Assert.Equal("WaitingForKitchen", round.Status);
        }

        var queued = (await kitchen.KitchenRounds()).Single().Lines;
        Assert.Equal([null, "GuestChangedMind"], queued.Select(l => l.VoidReason));
    }

    [Theory]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Cashiers_Managers_and_Owners_Void_items_of_a_Round_at_any_status(StaffRole role)
    {
        var (star, asha, roundId) = await ARoundOfKacchiAndBorhani();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.Accept(roundId, 15);
        await kitchen.MarkReady(roundId);
        var kacchi = (await kitchen.KitchenRounds()).Single().Lines.Single(l => l.Name == "Kacchi Biryani");
        var device = await StaffWith(star, role);
        (await device.StepUp(Pin)).EnsureSuccessStatusCode();

        var voided = await device.VoidItem(roundId, kacchi.Id, "WrongItem");

        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal(("Ready", true), (round.Status, round.Lines.Single(l => l.Id == kacchi.Id).Voided));
    }

    [Fact]
    public async Task Waiters_dont_Void()
    {
        var (star, _, roundId) = await ARoundOfKacchiAndBorhani();
        var line = (await (await app.SignedInStaff(star, StaffRole.Kitchen)).KitchenRounds()).Single().Lines[0];
        var waiter = await StaffWith(star, StaffRole.Waiter);
        (await waiter.StepUp(Pin)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.VoidItem(roundId, line.Id, "Other")).StatusCode);
    }

    [Fact]
    public async Task An_item_is_Voided_once_with_a_reason_from_the_list()
    {
        var (star, _, roundId) = await ARoundOfKacchiAndBorhani();
        var kitchen = await StaffWith(star, StaffRole.Kitchen);
        var line = (await kitchen.KitchenRounds()).Single().Lines[0];
        (await kitchen.StepUp(Pin)).EnsureSuccessStatusCode();

        var noReason = await kitchen.VoidItem(roundId, line.Id, "Because");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await kitchen.VoidItem(roundId, line.Id, "SoldOut")).StatusCode);

        var again = await kitchen.VoidItem(roundId, line.Id, "SoldOut");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("This item was Voided already.", await again.ProblemDetail());
    }

    [Fact]
    public async Task The_items_of_a_Round_Voided_whole_are_not_Voided_again()
    {
        var (star, _, roundId) = await ARoundOfKacchiAndBorhani();
        var kitchen = await StaffWith(star, StaffRole.Kitchen);
        var line = (await kitchen.KitchenRounds()).Single().Lines[0];
        (await kitchen.StepUp(Pin)).EnsureSuccessStatusCode();
        await kitchen.VoidRound(roundId, "MistakenOrPrank");

        var refused = await kitchen.VoidItem(roundId, line.Id, "Other");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("This Round was Voided.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task Another_Restaurants_item_is_not_found()
    {
        var (star, _, roundId) = await ARoundOfKacchiAndBorhani();
        var line = (await (await app.SignedInStaff(star, StaffRole.Kitchen)).KitchenRounds()).Single().Lines[0];
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherKitchen = await StaffWith(other, StaffRole.Kitchen);
        (await otherKitchen.StepUp(Pin)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await otherKitchen.VoidItem(roundId, line.Id, "Other")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherKitchen.VoidItem(Guid.NewGuid(), line.Id, "Other")).StatusCode);
    }

    private async Task<StaffDevice> StaffWith(SeededRestaurant star, StaffRole role)
    {
        var staff = await app.Staff(star, "Rina", Pin, role);
        var device = app.NewStaffDevice();
        (await device.SignIn(staff.Phone, Pin)).EnsureSuccessStatusCode();

        return device;
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, Guid RoundId)> ARoundOfKacchiAndBorhani()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var roundId = Guid.NewGuid();
        (await asha.SendRound(
                star.TableKey,
                roundId,
                new LineRequest(star.Items["Kacchi Biryani"], 1),
                new LineRequest(star.Items["Borhani"], 2)))
            .EnsureSuccessStatusCode();

        return (star, asha, roundId);
    }
}
