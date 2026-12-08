using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Kitchen marks a Menu Item Sold Out for the rest of the business day: Guests still see it, greyed, but can't
/// order it, until Kitchen puts it back or the business-day cut-off (04:00 unless the Restaurant says otherwise)
/// comes round.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class SoldOutTests(KhaidaiApp app)
{
    [Fact]
    public async Task Guests_see_a_Sold_Out_Menu_Item_but_cant_order_it_until_Kitchen_puts_it_back()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Tehari", 25_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        var phone = await app.SeatedGuestPhone(star);

        (await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();

        Assert.Equal(
            [("Kacchi Biryani", true), ("Tehari", false)],
            (await phone.Menu(star.TableKey)).Items.Select(i => (i.Name.En!, i.SoldOut)));
        var refused = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Tehari"], 1),
            new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("Kacchi Biryani is sold out today.", await refused.ProblemDetail());

        (await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"], soldOut: false)).EnsureSuccessStatusCode();

        Assert.False((await phone.Menu(star.TableKey)).Items[0].SoldOut);
        var sent = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
    }

    [Fact]
    public async Task Sold_Out_resets_by_itself_at_the_business_day_cut_off()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        var phone = await app.SeatedGuestPhone(star);

        app.MoveClockTo(new TimeOnly(22, 0));
        (await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();

        app.MoveClockTo(new TimeOnly(3, 59));
        Assert.True(Assert.Single((await phone.Menu(star.TableKey)).Items).SoldOut);

        app.MoveClockTo(new TimeOnly(4, 0));
        Assert.False(Assert.Single((await phone.Menu(star.TableKey)).Items).SoldOut);
        Assert.False(Assert.Single(Assert.Single(await kitchen.KitchenMenu()).Items).SoldOut);
        var sent = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
    }

    [Fact]
    public async Task Marked_after_midnight_it_stays_Sold_Out_until_that_mornings_cut_off()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        var phone = app.NewGuestPhone();

        app.MoveClockTo(new TimeOnly(1, 30));
        (await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();

        app.MoveClockTo(new TimeOnly(3, 0));
        Assert.True(Assert.Single((await phone.Menu(star.TableKey)).Items).SoldOut);

        app.MoveClockTo(new TimeOnly(4, 0));
        Assert.False(Assert.Single((await phone.Menu(star.TableKey)).Items).SoldOut);
    }

    [Fact]
    public async Task Kitchen_sees_every_Menu_Item_Guests_see_and_which_are_Sold_Out()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Tehari", 25_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var editor = manager.MenuEditor();
        var drafts = await editor.AddedCategory("Drafts");
        await editor.AddedItem(MenuEditor.Item(drafts.Id, "Secret Special", 50_000) with { Hidden = true });

        (await manager.MarkSoldOut(star.Items["Tehari"])).EnsureSuccessStatusCode();

        var category = Assert.Single(await manager.KitchenMenu());
        Assert.Equal("Mains", category.Name.En);
        Assert.Equal([("Kacchi Biryani", false), ("Tehari", true)], category.Items.Select(i => (i.Name.En!, i.SoldOut)));
        Assert.Contains("Marked Tehari Sold Out", (await editor.Edits()).Select(e => e.What));
        Assert.True((await editor.Menu()).Categories[0].Items.Single(i => i.Name.En == "Tehari").SoldOut);
    }

    [Fact]
    public async Task Every_Kitchen_screen_hears_when_a_Menu_Item_is_marked_Sold_Out()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await using var screen = await app.OpenKitchenScreen(star);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        (await manager.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();

        Assert.Equal("kitchen.sold-out", await screen.NextHint());
    }

    [Theory]
    [InlineData(StaffRole.Kitchen, HttpStatusCode.NoContent)]
    [InlineData(StaffRole.Manager, HttpStatusCode.NoContent)]
    [InlineData(StaffRole.Owner, HttpStatusCode.NoContent)]
    [InlineData(StaffRole.Waiter, HttpStatusCode.Forbidden)]
    [InlineData(StaffRole.Cashier, HttpStatusCode.Forbidden)]
    public async Task Kitchen_Managers_and_Owners_mark_Sold_Out(StaffRole role, HttpStatusCode expected)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var device = await app.SignedInStaff(star, role);

        var marked = await device.MarkSoldOut(star.Items["Kacchi Biryani"]);

        Assert.Equal(expected, marked.StatusCode);
        Assert.Equal(
            expected == HttpStatusCode.NoContent,
            Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items).SoldOut);
    }

    [Fact]
    public async Task Another_Restaurants_Menu_Item_cant_be_marked()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var dal = await app.Arrange.Restaurant(("Dal", 8_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        var marked = await kitchen.MarkSoldOut(dal.Items["Dal"]);

        Assert.Equal(HttpStatusCode.NotFound, marked.StatusCode);
        Assert.False(Assert.Single((await app.NewGuestPhone().Menu(dal.TableKey)).Items).SoldOut);
    }
}
