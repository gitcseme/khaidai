using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// A group plans what to eat from a distance: someone starts a Plan from a Restaurant's public page and shares its
/// link, and everyone with the link picks, live. Nothing reaches the Restaurant.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class PlanTests(KhaidaiApp app)
{
    [Fact]
    public async Task Starting_a_Plan_gives_it_an_unguessable_link_and_a_short_Plan_Code_without_look_alikes()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();

        var plans = new List<PlanDto>();
        for (var i = 0; i < 30; i++)
        {
            plans.Add(await asha.StartPlan(star, name: $"Plan {i}"));
        }

        // 128 random bits, in the URL as 22 characters of base64url.
        Assert.All(plans, p => Assert.Matches("^[A-Za-z0-9_-]{22}$", p.Key));
        Assert.Equal(plans.Count, plans.Select(p => p.Key).Distinct().Count());

        // 6 characters, never 0/O or 1/I, unique within the Restaurant.
        Assert.All(plans, p => Assert.Matches("^[A-HJ-NP-Z2-9]{6}$", p.Code));
        Assert.Equal(plans.Count, plans.Select(p => p.Code).Distinct().Count());

        var first = plans[0];
        Assert.Equal("Plan 0", first.Name);
        Assert.Equal(new PlanRestaurantDto(new Bilingual("Star Kabab", "স্টার কাবাব"), star.Slug), first.Restaurant);
        Assert.Equal("Asha", first.Me);
        var person = Assert.Single(first.People);
        Assert.Equal(("Asha", true), (person.Name, person.Mine));
        Assert.Empty(person.Lines);
    }

    [Fact]
    public async Task Anyone_with_the_link_sees_who_is_picking_and_joins_under_a_display_name()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, name: "Friday at Star Kabab", me: "Asha");
        var rafi = app.NewGuestPhone();

        var opened = await rafi.OpenPlan(plan.Key);
        Assert.Equal(("Friday at Star Kabab", plan.Code), (opened.Name, opened.Code));
        Assert.Equal(app.Clock.GetUtcNow().AddDays(30), opened.AvailableUntil);
        Assert.Null(opened.Me);
        Assert.Equal([("Asha", false)], opened.People.Select(p => (p.Name, p.Mine)));

        var noName = await rafi.JoinPlanResponse(plan.Key, " ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noName.StatusCode);
        Assert.Equal("Tell your friends your name.", await noName.ProblemDetail());

        (await rafi.JoinPlanResponse(plan.Key, " Rafi ")).EnsureSuccessStatusCode();

        // Each phone sees its own person first.
        var seenByRafi = await rafi.OpenPlan(plan.Key);
        Assert.Equal("Rafi", seenByRafi.Me);
        Assert.Equal([("Rafi", true), ("Asha", false)], seenByRafi.People.Select(p => (p.Name, p.Mine)));
        Assert.Equal([("Asha", true), ("Rafi", false)], (await asha.OpenPlan(plan.Key)).People.Select(p => (p.Name, p.Mine)));

        // Joining again only changes the name.
        (await rafi.JoinPlanResponse(plan.Key, "Rafiq")).EnsureSuccessStatusCode();
        Assert.Equal(["Rafiq", "Asha"], (await rafi.OpenPlan(plan.Key)).People.Select(p => p.Name));
    }

    [Fact]
    public async Task A_Plan_holds_at_most_20_people()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var plan = await app.NewGuestPhone().StartPlan(star, me: "Person 1");
        for (var i = 2; i <= 20; i++)
        {
            await app.JoinedPlan(plan.Key, $"Person {i}");
        }

        var full = await app.NewGuestPhone().JoinPlanResponse(plan.Key, "Person 21");

        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Equal("A Plan has at most 20 people, and this one is full.", await full.ProblemDetail());
        Assert.Equal("PeoplePerPlan", await full.Limit());
        Assert.Equal(20, (await app.NewGuestPhone().OpenPlan(plan.Key)).People.Count);
    }

    [Fact]
    public async Task Each_persons_picks_show_at_todays_prices_with_their_plain_total_under_one_Estimated_Bill()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        await app.BillSettings(star, vatPercent: 15, pricesIncludeVat: false, serviceChargePercent: 10);
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, me: "Asha");
        var rafi = await app.JoinedPlan(plan.Key, "Rafi");

        await asha.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 2));
        await rafi.Pick(plan.Key, new PickRequest(star.Items["Borhani"], 1));

        var seen = await rafi.OpenPlan(plan.Key);
        var (mine, ashas) = (seen.People[0], seen.People[1]);
        Assert.Equal(
            [("Borhani", 1, 8_000L, 8_000L, true)],
            mine.Lines.Select(l => (l.Name.En!, l.Quantity, l.UnitPricePoisha, l.TotalPoisha, l.OnMenu)));
        Assert.Equal(8_000, mine.TotalPoisha);
        Assert.Equal(
            [("Kacchi Biryani", 2, 42_000L, 84_000L, true)],
            ashas.Lines.Select(l => (l.Name.En!, l.Quantity, l.UnitPricePoisha, l.TotalPoisha, l.OnMenu)));
        Assert.Equal(84_000, ashas.TotalPoisha);

        // ৳920, service charge 10% ৳92, VAT 15% of ৳1,012 = ৳151.80; ৳1,163.80 rounds down to ৳1,163.
        Assert.Equal(new PlanEstimateDto(92_000, 10, 9_200, 15, false, 15_180, -80, 116_300), seen.EstimatedBill);

        // Today's prices: a new price shows at once, in the lines and the estimate alike.
        await app.Arrange.MenuPrice(star, "Kacchi Biryani", 45_000);
        var later = await rafi.OpenPlan(plan.Key);
        Assert.Equal(90_000, later.People[1].TotalPoisha);

        // ৳980, ৳98, VAT 15% of ৳1,078 = ৳161.70; ৳1,239.70 rounds down to ৳1,239.
        Assert.Equal(new PlanEstimateDto(98_000, 10, 9_800, 15, false, 16_170, -70, 123_900), later.EstimatedBill);
    }

    [Fact]
    public async Task A_pick_carries_its_Options_and_their_price_and_needs_the_required_ones()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 30_000) with
        {
            OptionGroups =
            [
                new OptionGroupRequest(
                    null,
                    new Bilingual("Portion", null),
                    PickSeveral: false,
                    Required: true,
                    MaxPicks: null,
                    [new OptionRequest(null, new Bilingual("Half", null), 0), new OptionRequest(null, new Bilingual("Full", null), 20_000)]),
            ],
        });
        var full = kacchi.OptionGroups[0].Options[1].Id;
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star);

        var noPortion = await asha.PickResponse(plan.Key, new PickRequest(kacchi.Id, 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noPortion.StatusCode);
        Assert.Equal("Pick a Portion for Kacchi Biryani.", await noPortion.ProblemDetail());

        await asha.Pick(plan.Key, new PickRequest(kacchi.Id, 2, [full]));

        var line = Assert.Single((await asha.OpenPlan(plan.Key)).People[0].Lines);
        Assert.Equal([full], line.OptionIds);
        Assert.Equal(["Full"], line.Options.Select(o => o.En));
        Assert.Equal((50_000, 100_000), (line.UnitPricePoisha, line.TotalPoisha));
    }

    [Fact]
    public async Task Menu_Items_outside_their_Serving_Hours_or_Sold_Out_today_can_still_be_picked_but_Hidden_ones_cant()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var editor = manager.MenuEditor();
        var breakfast = await editor.AddedCategory("Breakfast", "07:00", "11:00");
        var paratha = await editor.AddedItem(Item(breakfast.Id, "Paratha", 3_000));
        var secret = await editor.AddedItem(Item(breakfast.Id, "Chef's Experiment", 99_900) with { Hidden = true });
        (await manager.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();
        app.MoveClockTo(new TimeOnly(21, 0));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star);

        // Planning tonight for tomorrow's breakfast, and for a dish sold out only today.
        await asha.Pick(plan.Key, new PickRequest(paratha.Id, 4), new PickRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(
            ["Paratha", "Kacchi Biryani"],
            (await asha.OpenPlan(plan.Key)).People[0].Lines.Select(l => l.Name.En));

        var hidden = await asha.PickResponse(plan.Key, new PickRequest(secret.Id, 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, hidden.StatusCode);
        Assert.Equal("A line is not on this Restaurant's Menu.", await hidden.ProblemDetail());
    }

    [Fact]
    public async Task A_phone_changes_only_its_own_picks_and_the_last_change_wins()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, me: "Asha");

        await asha.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        await asha.Pick(plan.Key, new PickRequest(star.Items["Borhani"], 3));
        Assert.Equal(
            [("Borhani", 3)],
            (await asha.OpenPlan(plan.Key)).People[0].Lines.Select(l => (l.Name.En!, l.Quantity)));

        // A phone that hasn't joined picks nothing, and never for someone else.
        var stranger = await app.NewGuestPhone().PickResponse(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
        Assert.Equal("Join the Plan first.", await stranger.ProblemDetail());
        Assert.Single((await asha.OpenPlan(plan.Key)).People);

        var none = await asha.PickResponse(plan.Key, new PickRequest(star.Items["Borhani"], 0));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, none.StatusCode);
        var tooMany = await asha.PickResponse(plan.Key, new PickRequest(star.Items["Borhani"], 21));
        Assert.Equal("A line has a quantity of at most 20.", await tooMany.ProblemDetail());

        await asha.Pick(plan.Key);
        Assert.Empty((await asha.OpenPlan(plan.Key)).People[0].Lines);
    }

    [Fact]
    public async Task Everyone_on_the_Plans_screen_hears_when_someone_joins_or_picks()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, me: "Asha");
        await using var screen = await asha.OpenPlanScreen(app, plan.Key);

        var rafi = await app.JoinedPlan(plan.Key, "Rafi");
        Assert.Equal("plan.picks", await screen.NextHint());

        await rafi.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal("plan.picks", await screen.NextHint());
    }

    [Fact]
    public async Task Every_change_gives_a_Plan_30_more_days_and_the_job_deletes_it_30_days_after_the_last()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star);
        var quiet = await app.NewGuestPhone().StartPlan(star, name: "Never touched");

        app.Clock.Advance(TimeSpan.FromDays(20));
        await asha.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        var changedAt = app.Clock.GetUtcNow();
        Assert.Equal(changedAt.AddDays(30), (await asha.OpenPlan(plan.Key)).AvailableUntil);

        // 30 days after it started, the Plan nobody touched is deleted; the one changed since stays.
        app.Clock.Advance(TimeSpan.FromDays(10));
        await app.RunDueJobs();
        Assert.Equal(HttpStatusCode.NotFound, (await asha.OpenPlanResponse(quiet.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await asha.OpenPlanResponse(plan.Key)).StatusCode);

        app.Clock.Advance(TimeSpan.FromDays(20) - TimeSpan.FromMinutes(1));
        await app.RunDueJobs();
        Assert.Equal(HttpStatusCode.OK, (await asha.OpenPlanResponse(plan.Key)).StatusCode);

        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await app.RunDueJobs();
        Assert.Equal(HttpStatusCode.NotFound, (await asha.OpenPlanResponse(plan.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await asha.PickResponse(plan.Key)).StatusCode);
    }

    [Fact]
    public async Task A_link_to_no_Plan_finds_nothing()
    {
        var phone = app.NewGuestPhone();

        Assert.Equal(HttpStatusCode.NotFound, (await phone.OpenPlanResponse("AAAAAAAAAAAAAAAAAAAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await phone.JoinPlanResponse("AAAAAAAAAAAAAAAAAAAAAA", "Asha")).StatusCode);
    }

    [Fact]
    public async Task The_first_Plus_Plan_starts_the_Plan_with_that_dish_or_starts_nothing()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();

        var started = await asha.StartPlanResponse(star.Slug, "Friday", "Asha", new PickRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var plan = (await started.Content.ReadFromJsonAsync<PlanDto>())!;
        Assert.Equal([("Kacchi Biryani", 1)], plan.People[0].Lines.Select(l => (l.Name.En!, l.Quantity)));

        // A pick that can't be made starts no Plan, so trying again leaves none empty behind.
        var refused = await asha.StartPlanResponse(star.Slug, "Friday", "Asha", new PickRequest(Guid.NewGuid(), 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("A line is not on this Restaurant's Menu.", await refused.ProblemDetail());
        Assert.Null(refused.Headers.Location);
    }

    [Fact]
    public async Task A_Plan_needs_a_name_and_its_starters_display_name()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = app.NewGuestPhone();

        var noName = await asha.StartPlanResponse(star.Slug, " ", "Asha");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noName.StatusCode);
        Assert.Equal("Give the Plan a name.", await noName.ProblemDetail());

        var noMe = await asha.StartPlanResponse(star.Slug, "Friday", " ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noMe.StatusCode);
        Assert.Equal("Tell your friends your name.", await noMe.ProblemDetail());

        Assert.Equal(HttpStatusCode.NotFound, (await asha.StartPlanResponse("no-such-restaurant", "Friday", "Asha")).StatusCode);
    }
}
