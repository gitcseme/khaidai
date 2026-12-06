using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Every Menu edit is recorded against who made it: a Staff member, or Khaidai Admin editing the Menu on a
/// Restaurant's behalf with the same editor.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MenuEditHistoryTests(KhaidaiApp app)
{
    [Fact]
    public async Task Every_Menu_edit_is_recorded_against_the_Manager_who_made_it_newest_first()
    {
        var star = await app.Arrange.Restaurant();
        var rina = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var mains = await rina.AddedCategory("Mains");
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var kacchi = await rina.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await rina.UpdateItem(kacchi.Id, Item(mains.Id, "Kacchi Biryani", 45_000));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await rina.SetDefaultLanguage("bn");

        var edits = await rina.Edits();

        Assert.Equal(
            [
                "Set the default language to Bangla",
                "Changed Kacchi Biryani",
                "Added Kacchi Biryani to Mains",
                "Added the Category Mains",
            ],
            edits.Select(e => e.What));
        Assert.All(edits, e => Assert.Equal(("Staff", "Rina"), (e.Editor, e.By)));
        Assert.Equal(app.Clock.GetUtcNow(), edits[0].At);
    }

    [Fact]
    public async Task Khaidai_Admin_edits_any_Restaurants_Menu_recorded_against_them()
    {
        var star = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();
        var editor = admin.MenuEditor(star.Slug);

        var drinks = await editor.AddedCategory("Drinks", "পানীয়");
        await editor.AddedItem(Item(drinks.Id, "Borhani", 8_000));

        Assert.Equal(["Borhani"], (await app.NewGuestPhone().Menu(star.TableKey)).Items.Select(i => i.Name.En));
        var manager = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var edits = await manager.Edits();
        Assert.Equal(2, edits.Count);
        Assert.All(edits, e => Assert.Equal(("KhaidaiAdmin", KhaidaiApp.AdminEmail), (e.Editor, e.By)));
        Assert.Equal(edits, await editor.Edits());
    }

    [Fact]
    public async Task Khaidai_Admin_finds_each_Restaurant_to_edit_its_Menu()
    {
        var star = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();

        var restaurants = await admin.Restaurants();

        Assert.Contains(new AdminRestaurantDto(star.Slug, new Bilingual("Star Kabab", "স্টার কাবাব")), restaurants);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.MenuEditor("no-such-restaurant").MenuResponse()).StatusCode);
    }

    [Fact]
    public async Task Only_Khaidai_Admin_reaches_the_back_offices_Menu_editor()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var asStaff = new MenuEditor(owner.Http, $"{AdminDevice.RestaurantsPath}/{star.Slug}/menu");

        Assert.Equal(HttpStatusCode.Unauthorized, (await asStaff.MenuResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await asStaff.AddCategory(new Bilingual("Mains", null))).StatusCode);
    }
}
