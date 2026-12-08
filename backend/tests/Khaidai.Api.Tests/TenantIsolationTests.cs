using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// No Restaurant ever sees or changes another's data, through any endpoint. (ADR 0002: EF Core filters
/// scope every query, and Postgres row-level security backs them up.)
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class TenantIsolationTests(KhaidaiApp app)
{
    [Fact]
    public async Task Each_Restaurants_Kitchen_sees_only_its_own_Rounds()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Dal", 9_000));
        var starRound = Guid.NewGuid();
        var moonRound = Guid.NewGuid();
        await (await app.SeatedGuestPhone(star)).SendRound(star.TableKey, starRound, new LineRequest(star.Items["Kacchi Biryani"], 1));
        await (await app.SeatedGuestPhone(moon)).SendRound(moon.TableKey, moonRound, new LineRequest(moon.Items["Dal"], 3));

        await using var starKitchen = await app.OpenKitchenScreen(star);
        await using var moonKitchen = await app.OpenKitchenScreen(moon);

        Assert.Equal([starRound], (await starKitchen.Rounds()).Select(r => r.Id));
        Assert.Equal([moonRound], (await moonKitchen.Rounds()).Select(r => r.Id));
    }

    [Fact]
    public async Task A_Round_id_already_used_at_another_Restaurant_is_refused_and_changes_nothing_there()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Dal", 9_000));
        var roundId = Guid.NewGuid();
        await (await app.SeatedGuestPhone(star)).SendRound(star.TableKey, roundId, new LineRequest(star.Items["Kacchi Biryani"], 1));

        var reused = await (await app.SeatedGuestPhone(moon)).SendRound(moon.TableKey, roundId, new LineRequest(moon.Items["Dal"], 3));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        await using var starKitchen = await app.OpenKitchenScreen(star);
        await using var moonKitchen = await app.OpenKitchenScreen(moon);
        var round = Assert.Single(await starKitchen.Rounds());
        Assert.Equal([("Kacchi Biryani", 1)], round.Lines.Select(l => (l.Name, l.Quantity)));
        Assert.Empty(await moonKitchen.Rounds());
    }

    [Fact]
    public async Task A_Guest_at_one_Restaurants_Table_sees_only_that_Restaurants_Menu()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await app.Arrange.Restaurant(("Dal", 9_000));

        var menu = await app.NewGuestPhone().Menu(star.TableKey);

        Assert.Equal(["Kacchi Biryani"], menu.Items.Select(i => i.Name.En));
    }

    [Fact]
    public async Task A_Manager_neither_sees_nor_changes_another_Restaurants_Menu()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var starMenu = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var moonMenu = (await app.SignedInStaff(moon, StaffRole.Manager)).MenuEditor();
        var mains = await starMenu.AddedCategory("Mains");
        var dal = await moonMenu.AddedCategory("Dal");
        var moong = await moonMenu.AddedItem(MenuEditor.Item(dal.Id, "Moong Dal", 9_000));

        Assert.Equal(["Mains"], (await starMenu.Menu()).Categories.Select(c => c.Name.En));
        Assert.Equal(["Added the Category Mains"], (await starMenu.Edits()).Select(e => e.What));
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.RenameCategory(dal.Id, new Bilingual("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.AddItem(MenuEditor.Item(dal.Id, "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.UpdateItem(moong.Id, MenuEditor.Item(mains.Id, "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.OrderItems(dal.Id, moong.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await starMenu.OrderCategories(mains.Id, dal.Id)).StatusCode);

        var moonAfter = await moonMenu.Menu();
        Assert.Equal([new Bilingual("Dal", null)], moonAfter.Categories.Select(c => c.Name));
        Assert.Equal([("Moong Dal", 9_000L)], moonAfter.Categories[0].Items.Select(i => (i.Name.En, i.PricePoisha)));
    }

    [Fact]
    public async Task Khaidai_Admin_editing_one_Restaurants_Menu_cant_touch_another_Restaurants_Categories_or_Menu_Items_by_id()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();
        var starMenu = admin.MenuEditor(star.Slug);
        var moonMenu = admin.MenuEditor(moon.Slug);
        var mains = await starMenu.AddedCategory("Mains");
        var dal = await moonMenu.AddedCategory("Dal");
        var moong = await moonMenu.AddedItem(MenuEditor.Item(dal.Id, "Moong Dal", 9_000));

        Assert.Equal(["Mains"], (await starMenu.Menu()).Categories.Select(c => c.Name.En));
        Assert.Equal(["Added the Category Mains"], (await starMenu.Edits()).Select(e => e.What));
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.RenameCategory(dal.Id, new Bilingual("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.AddItem(MenuEditor.Item(dal.Id, "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.UpdateItem(moong.Id, MenuEditor.Item(mains.Id, "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starMenu.OrderItems(dal.Id, moong.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await starMenu.OrderCategories(mains.Id, dal.Id)).StatusCode);

        var moonAfter = await moonMenu.Menu();
        Assert.Equal([new Bilingual("Dal", null)], moonAfter.Categories.Select(c => c.Name));
        Assert.Equal([("Moong Dal", 9_000L)], moonAfter.Categories[0].Items.Select(i => (i.Name.En, i.PricePoisha)));
    }

    [Fact]
    public async Task Khaidai_Admin_on_a_device_where_a_Manager_is_signed_in_edits_the_Menu_of_the_Restaurant_in_the_URL()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var manager = await app.Staff(star, "Rina", KhaidaiApp.StaffPin, StaffRole.Manager);
        var device = await app.SignedInAdmin();
        (await device.SignIn(manager.Phone, KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();

        await device.MenuEditor(moon.Slug).AddedCategory("Dal");

        Assert.Equal(["Dal"], (await device.MenuEditor(moon.Slug).Menu()).Categories.Select(c => c.Name.En));
        Assert.Empty((await new MenuEditor(device.Http, MenuEditorScreens.StaffMenuPath).Menu()).Categories);
    }

    [Fact]
    public async Task A_Staff_device_opening_another_Restaurants_Table_sees_and_orders_from_that_Restaurant()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Dal", 9_000));
        var starWaiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var phone = new GuestPhone(starWaiter.Http);
        (await phone.EnterTableCode(moon.TableKey, await app.TableCode(moon))).EnsureSuccessStatusCode();
        var roundId = Guid.NewGuid();

        var menu = await phone.Menu(moon.TableKey);
        var sent = await phone.SendRound(moon.TableKey, roundId, new LineRequest(moon.Items["Dal"], 2));

        Assert.Equal(["Dal"], menu.Items.Select(i => i.Name.En));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        await using var moonKitchen = await app.OpenKitchenScreen(moon);
        await using var starKitchen = await app.OpenKitchenScreen(star);
        Assert.Equal([roundId], (await moonKitchen.Rounds()).Select(r => r.Id));
        Assert.Empty(await starKitchen.Rounds());
    }

    [Fact]
    public async Task Staff_are_signed_in_to_their_own_Restaurant_only()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var starOwner = await app.SignedInStaff(star, StaffRole.Owner);
        var moonOwner = await app.SignedInStaff(moon, StaffRole.Owner);

        Assert.Equal(star.Slug, (await starOwner.Me()).RestaurantSlug);
        Assert.Equal(moon.Slug, (await moonOwner.Me()).RestaurantSlug);
    }

    [Fact]
    public async Task A_Manager_neither_sees_nor_changes_another_Restaurants_team()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var starOwner = await app.SignedInStaff(star, StaffRole.Owner);
        var moonOwner = await app.SignedInStaff(moon, StaffRole.Owner);
        var phone = Phones.New();
        var jamal = await moonOwner.AddedStaff("Jamal", phone, StaffRole.Waiter);

        Assert.DoesNotContain(await starOwner.Team(), m => m.Id == jamal.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await starOwner.ClearPin(jamal.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starOwner.Deactivate(jamal.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starOwner.ChangeRoles(jamal.Id, StaffRole.Owner)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await starOwner.Reactivate(jamal.Id)).StatusCode);

        var unchanged = await moonOwner.Member(jamal.Id);
        Assert.Equal((true, "Waiting"), (unchanged.Active, unchanged.Pin));
        Assert.Equal(["Waiter"], unchanged.Roles);
    }

    [Fact]
    public async Task A_new_Restaurants_Owner_sees_an_empty_Kitchen_while_others_are_busy()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await (await app.SeatedGuestPhone(star))
            .SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        var phone = Phones.New();
        var admin = await app.SignedInAdmin();
        (await admin.CreateRestaurant($"moon-{Guid.NewGuid().ToString("N")[..8]}", "Karim", phone))
            .EnsureSuccessStatusCode();
        var karim = app.NewStaffDevice();
        (await karim.ChoosePin(phone, "4821")).EnsureSuccessStatusCode();

        var rounds = await karim.Http.GetFromJsonAsync<List<KitchenRoundDto>>(StaffDevice.KitchenRoundsPath);

        Assert.Empty(rounds!);
    }
}
