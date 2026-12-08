using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Menu Items ask Guests questions in Option Groups, such as Portion or Extras; Guests answer with Options, add a
/// note, and every sent line keeps its price, Options and note however the Menu changes later.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class OptionGroupTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_gives_a_Menu_Item_Option_Groups_and_Guests_at_the_Table_see_them()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");

        await editor.AddedItem(Kacchi(mains.Id));

        var kacchi = Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items);
        Assert.Equal(
            [
                (new Bilingual("Portion", "পরিমাণ"), false, true, (int?)null),
                (new Bilingual("Extras", "অতিরিক্ত"), true, false, (int?)2),
            ],
            kacchi.OptionGroups.Select(g => (g.Name, g.PickSeveral, g.Required, g.MaxPicks)));
        Assert.Equal(
            [
                (new Bilingual("Half", "হাফ"), 0L, (int?)1, (int?)1),
                (new Bilingual("Full", "ফুল"), 20_000L, (int?)2, (int?)3),
            ],
            kacchi.OptionGroups[0].Options.Select(o => (o.Name, o.PriceAdditionPoisha, o.ServesMin, o.ServesMax)));
        Assert.Equal(
            ["Extra egg", "Extra meat", "Borhani"],
            kacchi.OptionGroups[1].Options.Select(o => o.Name.En));
    }

    [Fact]
    public async Task Changing_a_Menu_Items_Options_keeps_the_ones_it_names_and_removes_the_rest()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Kacchi(mains.Id));
        var portion = kacchi.Group("Portion");

        var changed = await editor.UpdateItem(kacchi.Id, kacchi.AsRequest() with
        {
            OptionGroups =
            [
                portion.AsRequest() with
                {
                    Options =
                    [
                        new OptionRequest(portion.Option("Full").Id, new Bilingual("Full", "ফুল"), 25_000),
                        new OptionRequest(null, new Bilingual("Family", "ফ্যামিলি"), 60_000, ServesMin: 4),
                    ],
                },
            ],
        });

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var group = Assert.Single(Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items).OptionGroups);
        Assert.Equal(portion.Id, group.Id);
        Assert.Equal(
            [(portion.Option("Full").Id, "Full", 25_000L), (group.Options[1].Id, "Family", 60_000L)],
            group.Options.Select(o => (o.Id, o.Name.En!, o.PriceAdditionPoisha)));
        Assert.DoesNotContain(group.Options[1].Id, portion.Options.Select(o => o.Id));
    }

    public static TheoryData<string, Func<OptionGroupRequest, OptionGroupRequest>> NonsenseGroups => new()
    {
        { "a group with no name", g => g with { Name = new Bilingual(" ", null) } },
        { "a group with no Options", g => g with { Options = [] } },
        { "an Option with no name", g => g with { Options = [g.Options[0] with { Name = new Bilingual("", "") }] } },
        { "an Option that takes money off", g => g with { Options = [g.Options[0] with { PriceAdditionPoisha = -1_000 }] } },
        { "an Option adding part of a taka", g => g with { Options = [g.Options[0] with { PriceAdditionPoisha = 2_050 }] } },
        { "an Option serving nobody", g => g with { Options = [g.Options[0] with { ServesMin = 0 }] } },
        { "a maximum on a pick-one group", g => g with { PickSeveral = false, MaxPicks = 1 } },
        { "a maximum of none", g => g with { MaxPicks = 0 } },
        { "a maximum above the Options there are", g => g with { MaxPicks = 4 } },
    };

    [Theory]
    [MemberData(nameof(NonsenseGroups))]
    public async Task An_Option_Group_that_makes_no_sense_is_refused(
        string _,
        Func<OptionGroupRequest, OptionGroupRequest> nonsense)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = Kacchi(mains.Id);

        var response = await editor.AddItem(kacchi with { OptionGroups = [kacchi.OptionGroups![0], nonsense(kacchi.OptionGroups[1])] });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.NotNull(await response.ProblemDetail());
        Assert.Empty((await editor.Menu()).Categories[0].Items);
    }

    [Fact]
    public async Task A_sent_line_keeps_its_Options_note_and_price_with_Options_whatever_the_Menu_says_later()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Kacchi(mains.Id));
        var (portion, extras) = (kacchi.Group("Portion"), kacchi.Group("Extras"));

        var sent = await (await app.SeatedGuestPhone(star)).SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(
                kacchi.Id,
                2,
                [portion.Option("Full").Id, extras.Option("Extra egg").Id, extras.Option("Borhani").Id],
                "  less oil  "),
            new LineRequest(kacchi.Id, 1, [portion.Option("Half").Id], Note: " "));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);

        // The Full portion costs more and is renamed; the Extras go.
        await editor.UpdateItem(kacchi.Id, kacchi.AsRequest() with
        {
            PricePoisha = 35_000,
            OptionGroups =
            [
                portion.AsRequest() with
                {
                    Options = [new OptionRequest(portion.Option("Full").Id, new Bilingual("Full plate", null), 30_000)],
                },
            ],
        });

        await using var kitchen = await app.OpenKitchenScreen(star);
        var lines = Assert.Single(await kitchen.Rounds()).Lines;
        Assert.Equal(
            [
                ("Kacchi Biryani", 2, 61_000L, "Full, Extra egg, Borhani", "less oil"),
                ("Kacchi Biryani", 1, 30_000L, "Half", (string?)null),
            ],
            lines.Select(l => (l.Name, l.Quantity, l.UnitPricePoisha, string.Join(", ", l.Options), l.Note)));
    }

    public static TheoryData<string, string[], string> UnfinishedPicks => new()
    {
        { "no Portion", ["Extra egg"], "Pick a Portion for Kacchi Biryani." },
        { "two Portions", ["Half", "Full"], "Pick one Portion for Kacchi Biryani." },
        { "three Extras", ["Half", "Extra egg", "Extra meat", "Borhani"], "Pick at most 2 Extras for Kacchi Biryani." },
        { "the same Extra twice", ["Half", "Extra egg", "Extra egg"], "An Option is picked twice for Kacchi Biryani." },
    };

    [Theory]
    [MemberData(nameof(UnfinishedPicks))]
    public async Task A_line_whose_Options_break_its_Option_Groups_rules_is_refused(
        string _,
        string[] picks,
        string why)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Kacchi(mains.Id));
        var options = kacchi.OptionGroups.SelectMany(g => g.Options).ToDictionary(o => o.Name.En!, o => o.Id);

        var response = await (await app.SeatedGuestPhone(star)).SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(kacchi.Id, 1, picks.Select(p => options[p]).ToList()));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(why, await response.ProblemDetail());
        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Empty(await kitchen.Rounds());
    }

    [Fact]
    public async Task An_Option_of_another_Menu_Item_is_refused()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Kacchi(mains.Id));
        var tehari = await editor.AddedItem(Item(mains.Id, "Tehari", 25_000));

        var response = await (await app.SeatedGuestPhone(star)).SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(tehari.Id, 1, [kacchi.Group("Extras").Option("Extra egg").Id]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Tehari has no such Option. Reload the Menu and try again.", await response.ProblemDetail());
    }

    [Fact]
    public async Task A_note_has_at_most_100_characters()
    {
        var star = await app.Arrange.Restaurant(("Tehari", 25_000));
        var phone = await app.SeatedGuestPhone(star);

        var tooLong = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Tehari"], 1, Note: new string('ঝ', 101)));
        var justFits = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Tehari"], 1, Note: new string('ঝ', 100)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);
        Assert.Equal("A note has at most 100 characters.", await tooLong.ProblemDetail());
        Assert.Equal(HttpStatusCode.Created, justFits.StatusCode);
    }

    /// <summary>
    /// Kacchi Biryani at ৳300 a Half: Portion (pick one, required: Half, Full +৳200 serving 2–3) and Extras (pick
    /// up to 2: Extra egg +৳30, Extra meat +৳120, Borhani +৳80).
    /// </summary>
    private static MenuItemRequest Kacchi(Guid categoryId) =>
        Item(categoryId, "Kacchi Biryani", 30_000) with
        {
            ServesMin = 1,
            OptionGroups =
            [
                new OptionGroupRequest(
                    null,
                    new Bilingual("Portion", "পরিমাণ"),
                    PickSeveral: false,
                    Required: true,
                    MaxPicks: null,
                    [
                        new OptionRequest(null, new Bilingual("Half", "হাফ"), 0, ServesMin: 1),
                        new OptionRequest(null, new Bilingual("Full", "ফুল"), 20_000, ServesMin: 2, ServesMax: 3),
                    ]),
                new OptionGroupRequest(
                    null,
                    new Bilingual("Extras", "অতিরিক্ত"),
                    PickSeveral: true,
                    Required: false,
                    MaxPicks: 2,
                    [
                        new OptionRequest(null, new Bilingual("Extra egg", null), 3_000),
                        new OptionRequest(null, new Bilingual("Extra meat", null), 12_000),
                        new OptionRequest(null, new Bilingual("Borhani", "বোরহানি"), 8_000),
                    ]),
            ],
        };
}
