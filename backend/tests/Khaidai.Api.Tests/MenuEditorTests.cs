using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>A Manager builds the Menu in the Staff app, and Guests at the Table see it.</summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MenuEditorTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_adds_a_Category_and_a_Menu_Item_and_Guests_at_the_Table_see_it()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var starters = await editor.AddedCategory("Starters", "স্টার্টার");
        await editor.AddedItem(new MenuItemRequest(
            starters.Id,
            new Bilingual("Chicken Corn Soup", "চিকেন কর্ন স্যুপ"),
            new Bilingual("Thick and peppery", "ঘন ও ঝাল"),
            new Bilingual("Slow-cooked chicken stock with sweet corn and egg.", null),
            new Bilingual("Chicken, corn, egg, pepper", "মুরগি, ভুট্টা, ডিম, গোলমরিচ"),
            PricePoisha: 18_000,
            ServesMin: 2,
            ServesMax: 3,
            Hidden: false));

        var menu = await app.NewGuestPhone().Menu(star.TableKey);

        var category = Assert.Single(menu.Categories);
        Assert.Equal(new Bilingual("Starters", "স্টার্টার"), category.Name);
        var soup = Assert.Single(category.Items);
        Assert.Equal(new Bilingual("Chicken Corn Soup", "চিকেন কর্ন স্যুপ"), soup.Name);
        Assert.Equal(new Bilingual("Thick and peppery", "ঘন ও ঝাল"), soup.ShortDescription);
        Assert.Equal(new Bilingual("Slow-cooked chicken stock with sweet corn and egg.", null), soup.LongDescription);
        Assert.Equal(new Bilingual("Chicken, corn, egg, pepper", "মুরগি, ভুট্টা, ডিম, গোলমরিচ"), soup.Ingredients);
        Assert.Equal((18_000L, 2, 3), (soup.PricePoisha, soup.ServesMin, soup.ServesMax));
    }

    [Fact]
    public async Task Hidden_Menu_Items_never_reach_Guests_nor_can_they_be_ordered()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var drafts = await editor.AddedCategory("Drafts");
        await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        var secret = await editor.AddedItem(Item(mains.Id, "Chef's Experiment", 99_900) with { Hidden = true });
        await editor.AddedItem(Item(drafts.Id, "Next Week's Special", 50_000) with { Hidden = true });
        var phone = app.NewGuestPhone();

        var menu = await phone.Menu(star.TableKey);
        var ordered = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(secret.Id, 1));

        var category = Assert.Single(menu.Categories);
        Assert.Equal(["Kacchi Biryani"], category.Items.Select(i => i.Name.En));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ordered.StatusCode);
        Assert.Equal([false, true], (await editor.Menu()).Categories[0].Items.Select(i => i.Hidden));
    }

    [Fact]
    public async Task A_Menu_Item_needs_a_name_in_at_least_one_language()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        var nameless = await editor.AddItem(Item(mains.Id, "x", 10_000) with { Name = new Bilingual("  ", "") });
        var banglaOnly = await editor.AddItem(Item(mains.Id, "x", 10_000) with { Name = new Bilingual(null, " ফুচকা ") });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, nameless.StatusCode);
        Assert.Equal(HttpStatusCode.OK, banglaOnly.StatusCode);
        var item = Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items);
        Assert.Equal(new Bilingual(null, "ফুচকা"), item.Name);
    }

    public static TheoryData<string, Func<MenuItemRequest, MenuItemRequest>> NonsenseItems => new()
    {
        { "a negative price", i => i with { PricePoisha = -100 } },
        { "a price over a million taka", i => i with { PricePoisha = 100_000_100 } },
        { "serves nobody", i => i with { ServesMin = 0, ServesMax = 0 } },
        { "serves a range the wrong way round", i => i with { ServesMin = 4, ServesMax = 2 } },
        { "serves up to a number, from none", i => i with { ServesMin = null, ServesMax = 3 } },
        { "a name too long to show", i => i with { Name = new Bilingual(new string('a', 81), null) } },
        { "a short description too long for a Menu row", i => i with { ShortDescription = new Bilingual(null, new string('ক', 141)) } },
    };

    [Theory]
    [MemberData(nameof(NonsenseItems))]
    public async Task A_Menu_Item_that_makes_no_sense_is_refused(string _, Func<MenuItemRequest, MenuItemRequest> nonsense)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        var response = await editor.AddItem(nonsense(Item(mains.Id, "Kacchi Biryani", 42_000)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Empty((await editor.Menu()).Categories[0].Items);
    }

    [Fact]
    public async Task A_price_is_in_whole_taka()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));

        var added = await editor.AddItem(Item(mains.Id, "Tehari", 25_050));
        var changed = await editor.UpdateItem(kacchi.Id, Item(mains.Id, "Kacchi Biryani", 42_001));

        Assert.Equal(
            [HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity],
            [added.StatusCode, changed.StatusCode]);
        Assert.Equal(
            "A price is a whole number of taka, from 0 to 1,000,000.",
            (await added.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        Assert.Equal([42_000L], (await editor.Menu()).Categories[0].Items.Select(i => i.PricePoisha));
    }

    [Fact]
    public async Task A_price_set_in_the_editor_is_what_Guests_see_and_the_Kitchen_charges()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        var phone = app.NewGuestPhone();

        var onTheMenu = Assert.Single((await phone.Menu(star.TableKey)).Items).PricePoisha;
        await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(kacchi.Id, 1));

        await using var kitchen = await app.OpenKitchenScreen(star);
        var line = Assert.Single(Assert.Single(await kitchen.Rounds()).Lines);
        Assert.Equal(
            (42_000L, 42_000L, 42_000L),
            (kacchi.PricePoisha, onTheMenu, line.UnitPricePoisha));
    }

    [Fact]
    public async Task A_Menu_Item_named_only_in_Bangla_reaches_the_Kitchen_by_that_name()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var snacks = await editor.AddedCategory(null, "নাস্তা");
        var fuchka = await editor.AddedItem(Item(snacks.Id, "x", 6_000) with { Name = new Bilingual(null, "ফুচকা") });

        await app.NewGuestPhone().SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(fuchka.Id, 2));

        await using var kitchen = await app.OpenKitchenScreen(star);
        var line = Assert.Single(Assert.Single(await kitchen.Rounds()).Lines);
        Assert.Equal(("ফুচকা", 2), (line.Name, line.Quantity));
    }

    [Fact]
    public async Task Serves_N_is_one_number_or_a_range()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        await editor.AddedItem(Item(mains.Id, "Platter", 120_000) with { ServesMin = 4 });
        await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000) with { ServesMin = 2, ServesMax = 3 });
        await editor.AddedItem(Item(mains.Id, "Borhani", 8_000));

        Assert.Equal(
            [(4, 4), (2, 3), ((int?)null, (int?)null)],
            (await app.NewGuestPhone().Menu(star.TableKey)).Items.Select(i => (i.ServesMin, i.ServesMax)));
    }

    [Fact]
    public async Task A_Category_needs_a_name_in_at_least_one_language()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var nameless = await editor.AddCategory(new Bilingual(" ", null));
        var banglaOnly = await editor.AddCategory(new Bilingual(null, "পানীয়"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, nameless.StatusCode);
        Assert.Equal(HttpStatusCode.OK, banglaOnly.StatusCode);
        Assert.Equal([new Bilingual(null, "পানীয়")], (await editor.Menu()).Categories.Select(c => c.Name));
    }

    [Fact]
    public async Task A_Manager_orders_Categories_and_the_Menu_Items_in_one_and_Guests_see_that_order()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var drinks = await editor.AddedCategory("Drinks");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        var tehari = await editor.AddedItem(Item(mains.Id, "Tehari", 25_000));
        var morog = await editor.AddedItem(Item(mains.Id, "Morog Polao", 38_000));
        await editor.AddedItem(Item(drinks.Id, "Borhani", 8_000));

        Assert.Equal(HttpStatusCode.NoContent, (await editor.OrderCategories(drinks.Id, mains.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await editor.OrderItems(mains.Id, morog.Id, kacchi.Id, tehari.Id)).StatusCode);

        var menu = await app.NewGuestPhone().Menu(star.TableKey);
        Assert.Equal(["Drinks", "Mains"], menu.Categories.Select(c => c.Name.En));
        Assert.Equal(["Morog Polao", "Kacchi Biryani", "Tehari"], menu.Categories[1].Items.Select(i => i.Name.En));
    }

    [Fact]
    public async Task An_order_that_leaves_out_or_adds_anything_is_refused()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var drinks = await editor.AddedCategory("Drinks");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        var tehari = await editor.AddedItem(Item(mains.Id, "Tehari", 25_000));
        var borhani = await editor.AddedItem(Item(drinks.Id, "Borhani", 8_000));

        var missing = await editor.OrderCategories(drinks.Id);
        var repeated = await editor.OrderCategories(drinks.Id, mains.Id, drinks.Id);
        var fromAnotherCategory = await editor.OrderItems(mains.Id, borhani.Id, tehari.Id, kacchi.Id);

        Assert.Equal(
            [HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity],
            [missing.StatusCode, repeated.StatusCode, fromAnotherCategory.StatusCode]);
        var menu = await editor.Menu();
        Assert.Equal(["Mains", "Drinks"], menu.Categories.Select(c => c.Name.En));
        Assert.Equal(["Kacchi Biryani", "Tehari"], menu.Categories[0].Items.Select(i => i.Name.En));
    }

    [Fact]
    public async Task A_Manager_changes_a_Menu_Item_and_Guests_see_the_change_at_once()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));

        var changed = await editor.UpdateItem(kacchi.Id, Item(mains.Id, "Kacchi Biryani (Full)", 45_000) with
        {
            Name = new Bilingual("Kacchi Biryani (Full)", "কাচ্চি বিরিয়ানি (ফুল)"),
            ServesMin = 2,
        });

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var item = Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items);
        Assert.Equal(
            (kacchi.Id, new Bilingual("Kacchi Biryani (Full)", "কাচ্চি বিরিয়ানি (ফুল)"), 45_000L, (int?)2),
            (item.Id, item.Name, item.PricePoisha, item.ServesMin));
    }

    [Fact]
    public async Task A_Menu_Item_moved_to_another_Category_goes_to_its_end()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var drinks = await editor.AddedCategory("Drinks");
        var borhani = await editor.AddedItem(Item(mains.Id, "Borhani", 8_000));
        await editor.AddedItem(Item(drinks.Id, "Lassi", 12_000));

        (await editor.UpdateItem(borhani.Id, Item(drinks.Id, "Borhani", 8_000))).EnsureSuccessStatusCode();

        var menu = await editor.Menu();
        Assert.Empty(menu.Categories[0].Items);
        Assert.Equal(["Lassi", "Borhani"], menu.Categories[1].Items.Select(i => i.Name.En));
    }

    [Fact]
    public async Task A_Manager_renames_a_Category()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var drinks = await editor.AddedCategory("Drinks");

        var renamed = await editor.RenameCategory(drinks.Id, new Bilingual("Cold Drinks", "ঠান্ডা পানীয়"));
        var blanked = await editor.RenameCategory(drinks.Id, new Bilingual("", null));

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blanked.StatusCode);
        Assert.Equal([new Bilingual("Cold Drinks", "ঠান্ডা পানীয়")], (await editor.Menu()).Categories.Select(c => c.Name));
    }

    [Fact]
    public async Task Guests_see_the_Menu_first_in_the_language_the_Restaurant_chooses_English_until_it_does()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var phone = app.NewGuestPhone();
        var before = (await phone.Menu(star.TableKey)).DefaultLanguage;

        var toBangla = await editor.SetDefaultLanguage("bn");
        var toFrench = await editor.SetDefaultLanguage("fr");

        Assert.Equal("en", before);
        Assert.Equal(HttpStatusCode.NoContent, toBangla.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, toFrench.StatusCode);
        Assert.Equal("bn", (await phone.Menu(star.TableKey)).DefaultLanguage);
        Assert.Equal("bn", (await editor.Menu()).DefaultLanguage);
    }

    [Fact]
    public async Task Changing_what_isnt_there_finds_nothing()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));

        Assert.Equal(HttpStatusCode.NotFound, (await editor.UpdateItem(Guid.NewGuid(), Item(mains.Id, "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.UpdateItem(kacchi.Id, Item(Guid.NewGuid(), "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.AddItem(Item(Guid.NewGuid(), "x", 100))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.RenameCategory(Guid.NewGuid(), new Bilingual("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.OrderItems(Guid.NewGuid())).StatusCode);
        Assert.Empty(await (await editor.OrderItems(Guid.NewGuid())).Content.ReadAsByteArrayAsync());
    }
    [Theory]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Managers_and_Owners_edit_the_Menu(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, role)).MenuEditor();

        Assert.Equal(HttpStatusCode.OK, (await editor.AddCategory(new Bilingual("Mains", null))).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Kitchen_Waiter_and_Cashier_Staff_dont_edit_the_Menu(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, role)).MenuEditor();

        Assert.Equal(HttpStatusCode.Forbidden, (await editor.MenuResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.AddCategory(new Bilingual("Mains", null))).StatusCode);
    }

    [Fact]
    public async Task Nobody_reaches_the_Menu_editor_without_signing_in()
    {
        var editor = app.NewStaffDevice().MenuEditor();

        Assert.Equal(HttpStatusCode.Unauthorized, (await editor.MenuResponse()).StatusCode);
    }
}
