using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Guests see what is in a dish from a fixed list of tags and a spice level, and the Manager's Recommended picks,
/// at most 5 of them.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MenuTagsAndRecommendedTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_tags_Menu_Items_and_Guests_at_the_Table_see_the_tags_and_spice_level()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        await editor.AddedItem(Item(mains.Id, "Beef Kala Bhuna", 38_000) with
        {
            Tags = ["ContainsBeef", "ContainsNuts"],
            SpiceLevel = 3,
        });
        await editor.AddedItem(Item(mains.Id, "Shobji Khichuri", 18_000) with { Tags = ["Vegetarian"], SpiceLevel = 0 });
        await editor.AddedItem(Item(mains.Id, "Plain Rice", 5_000));

        var menu = await app.NewGuestPhone().Menu(star.TableKey);

        Assert.Equal(
            [
                ("Beef Kala Bhuna", "ContainsBeef,ContainsNuts", (int?)3),
                ("Shobji Khichuri", "Vegetarian", (int?)0),
                ("Plain Rice", "", (int?)null),
            ],
            menu.Items.Select(i => (i.Name.En!, string.Join(",", i.Tags), i.SpiceLevel)));
    }

    public static TheoryData<string, Func<MenuItemRequest, MenuItemRequest>> NonsenseTags => new()
    {
        { "a tag off the fixed list", i => i with { Tags = ["Halal"] } },
        { "a tag given twice", i => i with { Tags = ["Vegetarian", "Vegetarian"] } },
        { "a spice level below 0", i => i with { SpiceLevel = -1 } },
        { "a spice level above 3", i => i with { SpiceLevel = 4 } },
    };

    [Theory]
    [MemberData(nameof(NonsenseTags))]
    public async Task Tags_off_the_fixed_list_are_refused(string _, Func<MenuItemRequest, MenuItemRequest> nonsense)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        var response = await editor.AddItem(nonsense(Item(mains.Id, "Kacchi Biryani", 42_000)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.NotNull(await response.ProblemDetail());
        Assert.Empty((await editor.Menu()).Categories[0].Items);
    }

    [Fact]
    public async Task A_Manager_picks_Recommended_Menu_Items_and_Guests_see_which()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000) with { Recommended = true });
        var tehari = await editor.AddedItem(Item(mains.Id, "Tehari", 25_000));

        (await editor.UpdateItem(tehari.Id, tehari.AsRequest() with { Recommended = true })).EnsureSuccessStatusCode();

        var menu = await app.NewGuestPhone().Menu(star.TableKey);
        Assert.Equal([true, true], menu.Items.Select(i => i.Recommended));
        Assert.Equal([true, true], (await editor.Menu()).Categories[0].Items.Select(i => i.Recommended));
    }

    [Fact]
    public async Task A_Restaurant_has_at_most_5_Recommended_Menu_Items()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        for (var i = 1; i <= 5; i++)
        {
            await editor.AddedItem(Item(mains.Id, $"Special {i}", 30_000) with { Recommended = true });
        }

        var plain = await editor.AddedItem(Item(mains.Id, "Plain Rice", 5_000));

        var added = await editor.AddItem(Item(mains.Id, "Special 6", 30_000) with { Recommended = true });
        var changed = await editor.UpdateItem(plain.Id, plain.AsRequest() with { Recommended = true });
        var unchanged = await editor.UpdateItem(
            (await editor.Menu()).Categories[0].Items[0].Id,
            (await editor.Menu()).Categories[0].Items[0].AsRequest() with { PricePoisha = 32_000 });

        Assert.Equal(HttpStatusCode.Conflict, added.StatusCode);
        Assert.Equal("A Restaurant has at most 5 Recommended Menu Items. Take one off first.", await added.ProblemDetail());
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(5, (await app.NewGuestPhone().Menu(star.TableKey)).Items.Count(i => i.Recommended));
    }
}
