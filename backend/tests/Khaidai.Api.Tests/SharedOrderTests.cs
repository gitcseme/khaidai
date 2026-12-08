using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>Every phone at a Table shares one Order: each sees the others' Carts live, and every Round.</summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class SharedOrderTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Guest_picks_a_display_name_when_they_join_the_Table()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = app.NewGuestPhone();
        var code = await app.TableCode(star);

        var unnamed = await phone.EnterTableCode(star.TableKey, code, name: "  ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unnamed.StatusCode);
        Assert.Equal("Tell the Table your name.", await unnamed.ProblemDetail());
        Assert.False(await phone.IsJoined(star.TableKey));

        var named = await phone.EnterTableCode(star.TableKey, code, name: " Asha ");
        Assert.Equal(HttpStatusCode.OK, named.StatusCode);
        Assert.Equal(new JoinedDto(true, "Asha"), await phone.Joined(star.TableKey));
    }

    [Fact]
    public async Task Every_other_phone_at_the_Table_sees_a_Guests_Cart_with_its_Options_and_notes()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var full = Guid.NewGuid();

        var published = await asha.PublishCart(
            star.TableKey,
            new CartLineDto(star.Items["Kacchi Biryani"], 2, [full], "less oil"),
            new CartLineDto(star.Items["Borhani"], 1));
        Assert.Equal(HttpStatusCode.NoContent, published.StatusCode);

        var seenByRafi = await rafi.TableOrder(star.TableKey);
        Assert.Equal("Rafi", seenByRafi.Me);
        var cart = Assert.Single(seenByRafi.Carts);
        Assert.Equal("Asha", cart.Guest);
        Assert.Equal(
            [(star.Items["Kacchi Biryani"], 2, (Guid[])[full], "less oil"), (star.Items["Borhani"], 1, [], null)],
            cart.Lines.Select(l => (l.MenuItemId, l.Quantity, l.OptionIds!.ToArray(), l.Note)));

        // Her own Cart stays on her phone; she sees the others'.
        Assert.Empty((await asha.TableOrder(star.TableKey)).Carts);
    }

    [Fact]
    public async Task A_phone_publishes_only_its_own_Cart()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var nila = await app.SeatedGuestPhone(star, "Nila");

        await asha.PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 1));
        await rafi.PublishCart(star.TableKey, new CartLineDto(star.Items["Borhani"], 3));
        await rafi.PublishCart(star.TableKey);

        var cart = Assert.Single((await nila.TableOrder(star.TableKey)).Carts);
        Assert.Equal(("Asha", star.Items["Kacchi Biryani"]), (cart.Guest, Assert.Single(cart.Lines).MenuItemId));
    }

    [Fact]
    public async Task A_phone_that_hasnt_entered_the_Table_Code_neither_sees_the_Order_nor_publishes_a_Cart()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await (await app.SeatedGuestPhone(star)).PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 1));
        var stranger = app.NewGuestPhone();

        var seen = await stranger.TableOrderResponse(star.TableKey);
        var published = await stranger.PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.Forbidden, seen.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, published.StatusCode);
        Assert.Equal("Enter the Table Code first. Ask Staff for it.", await published.ProblemDetail());
    }

    [Fact]
    public async Task Every_phone_sees_every_Round_with_who_sent_it_its_items_and_its_status()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var ashasRound = Guid.NewGuid();
        var rafisRound = Guid.NewGuid();

        (await asha.SendRound(
            star.TableKey,
            ashasRound,
            new LineRequest(star.Items["Kacchi Biryani"], 2, Note: "less oil"))).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        (await rafi.SendRound(
            star.TableKey,
            rafisRound,
            new LineRequest(star.Items["Borhani"], 1),
            new LineRequest(star.Items["Kacchi Biryani"], 1))).EnsureSuccessStatusCode();

        var rounds = (await rafi.TableOrder(star.TableKey)).Rounds;

        Assert.Equal(
            [(ashasRound, "Asha", false, "WaitingForKitchen"), (rafisRound, "Rafi", true, "WaitingForKitchen")],
            rounds.Select(r => (r.Id, r.By, r.Mine, r.Status)));
        Assert.Equal(
            [(star.Items["Kacchi Biryani"], "Kacchi Biryani", 2, "less oil")],
            rounds[0].Lines.Select(l => (l.MenuItemId, l.Name.En, l.Quantity, l.Note)));
        Assert.Equal(
            [("Borhani", 1), ("Kacchi Biryani", 1)],
            rounds[1].Lines.Select(l => (l.Name.En!, l.Quantity)));
    }

    [Fact]
    public async Task A_Round_takes_the_place_of_its_Guests_Cart()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var line = new CartLineDto(star.Items["Kacchi Biryani"], 1);
        await asha.PublishCart(star.TableKey, line);
        await rafi.PublishCart(star.TableKey, line);

        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(line.MenuItemId, 1)))
            .EnsureSuccessStatusCode();

        var seenByNila = await (await app.SeatedGuestPhone(star, "Nila")).TableOrder(star.TableKey);
        Assert.Equal(["Rafi"], seenByNila.Carts.Select(c => c.Guest));
        Assert.Equal("Asha", Assert.Single(seenByNila.Rounds).By);
    }

    [Fact]
    public async Task Every_joined_phone_is_told_live_when_a_Cart_changes_or_a_Round_arrives()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await using var rafi = await (await app.SeatedGuestPhone(star, "Rafi")).OpenTableScreen(app, star.TableKey);

        await asha.PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 1));
        Assert.Equal("table.order", await rafi.NextHint());

        await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal("table.order", await rafi.NextHint());
    }

    [Fact]
    public async Task Another_Restaurants_Table_hears_nothing()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Dal", 9_000));
        await using var moonPhone = await (await app.SeatedGuestPhone(moon)).OpenTableScreen(app, moon.TableKey);

        await (await app.SeatedGuestPhone(star)).PublishCart(star.TableKey, new CartLineDto(star.Items["Kacchi Biryani"], 1));

        Assert.False(await moonPhone.HeardAHintWithin(TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public async Task A_phone_that_hasnt_entered_the_Table_Code_cant_listen_to_the_Table()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));

        await Assert.ThrowsAnyAsync<Exception>(() => app.NewGuestPhone().OpenTableScreen(app, star.TableKey));
    }

    [Fact]
    public async Task A_Cart_line_needs_a_quantity_and_a_short_note()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star);
        var item = star.Items["Kacchi Biryani"];

        var none = await asha.PublishCart(star.TableKey, new CartLineDto(item, 0));
        var longNote = await asha.PublishCart(star.TableKey, new CartLineDto(item, 1, Note: new string('x', 101)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, none.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, longNote.StatusCode);
    }
}
