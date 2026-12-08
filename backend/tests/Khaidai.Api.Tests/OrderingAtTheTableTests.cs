using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class OrderingAtTheTableTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Guest_who_opens_a_Tables_URL_sees_that_Restaurants_Menu()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var phone = app.NewGuestPhone();

        var menu = await phone.Menu(star.TableKey);

        Assert.Equal(new Bilingual("Star Kabab", "স্টার কাবাব"), menu.Restaurant);
        Assert.Equal("7", menu.Table);
        Assert.Equal(
            [("Kacchi Biryani", 42_000L), ("Borhani", 8_000L)],
            menu.Items.Select(i => (i.Name.En, i.PricePoisha)));
    }

    [Fact]
    public async Task A_Round_sent_from_a_Table_opens_its_Order_and_reaches_the_Kitchen()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var phone = await app.SeatedGuestPhone(star);
        var roundId = Guid.NewGuid();

        var response = await phone.SendRound(
            star.TableKey,
            roundId,
            new LineRequest(star.Items["Kacchi Biryani"], 2),
            new LineRequest(star.Items["Borhani"], 1));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/rounds/{roundId}", response.Headers.Location?.ToString());
        var sent = (await response.Content.ReadFromJsonAsync<RoundSent>())!;
        Assert.Equal(roundId, sent.RoundId);

        await using var kitchen = await app.OpenKitchenScreen(star);
        var round = Assert.Single(await kitchen.Rounds());
        Assert.Equal((roundId, sent.OrderId, "7"), (round.Id, round.OrderId, round.Table));
        Assert.Equal(app.Clock.GetUtcNow(), round.SentAt);
        Assert.Equal(
            [("Kacchi Biryani", 2, 42_000L), ("Borhani", 1, 8_000L)],
            round.Lines.Select(l => (l.Name, l.Quantity, l.UnitPricePoisha)));
    }

    [Fact]
    public async Task Every_phone_at_a_Table_sends_its_Rounds_into_the_same_open_Order()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = await app.SeatedGuestPhone(star);
        var rafi = await app.SeatedGuestPhone(star);

        var first = await Sent(
            await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)));
        var second = await Sent(
            await rafi.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Borhani"], 1)));

        Assert.Equal(first.OrderId, second.OrderId);
    }

    [Fact]
    public async Task Resending_a_Round_after_a_dropped_connection_never_creates_a_second_Round()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        var roundId = Guid.NewGuid();
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);

        var first = await phone.SendRound(star.TableKey, roundId, line);
        var retry = await phone.SendRound(star.TableKey, roundId, line);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(await Sent(first), await Sent(retry));

        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Single(await kitchen.Rounds());
    }

    [Fact]
    public async Task Retries_racing_each_other_still_leave_exactly_one_Round()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        var roundId = Guid.NewGuid();
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => phone.SendRound(star.TableKey, roundId, line)));

        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode));

        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Single(await kitchen.Rounds());
    }

    [Fact]
    public async Task A_sent_line_keeps_the_price_it_had_when_the_Round_arrived()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));

        await app.Arrange.MenuPrice(star, "Kacchi Biryani", 45_000);

        await using var kitchen = await app.OpenKitchenScreen(star);
        var line = Assert.Single(Assert.Single(await kitchen.Rounds()).Lines);
        Assert.Equal(42_000L, line.UnitPricePoisha);

        var menuItem = Assert.Single((await phone.Menu(star.TableKey)).Items);
        Assert.Equal(45_000L, menuItem.PricePoisha);
    }

    [Fact]
    public async Task The_Kitchen_screen_is_told_live_when_a_Round_arrives_and_reloads_to_see_it()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Empty(await kitchen.Rounds());

        var roundId = Guid.NewGuid();
        await (await app.SeatedGuestPhone(star))
            .SendRound(star.TableKey, roundId, new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal("kitchen.rounds", await kitchen.NextHint());
        Assert.Equal(roundId, Assert.Single(await kitchen.Rounds()).Id);
    }

    [Fact]
    public async Task Another_Restaurants_Kitchen_hears_nothing()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        await using var otherKitchen = await app.OpenKitchenScreen(other);

        await (await app.SeatedGuestPhone(star))
            .SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.False(await otherKitchen.HeardAHintWithin(TimeSpan.FromMilliseconds(500)));
        Assert.Empty(await otherKitchen.Rounds());
    }

    [Fact]
    public async Task A_Round_with_a_dish_from_another_Restaurants_Menu_is_refused()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var other = await app.Arrange.Restaurant(("Dal", 9_000));

        var response = await (await app.SeatedGuestPhone(star))
            .SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(other.Items["Dal"], 1));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("A line is not on this Restaurant's Menu.", await response.ProblemDetail());

        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Empty(await kitchen.Rounds());
    }

    private static async Task<RoundSent> Sent(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<RoundSent>())!;
    }
}
