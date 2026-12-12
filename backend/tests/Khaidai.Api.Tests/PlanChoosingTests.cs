using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// At the Table, after the Table Code, one Guest chooses the group's Plan: everyone's picks land in their Cart, marked
/// with who picked them, at today's prices, ready to send as one Round. The Plan is not used up.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class PlanChoosingTests(KhaidaiApp app)
{
    [Fact]
    public async Task The_Choose_Plan_sheet_lists_the_Plans_this_phone_opened_for_this_Restaurant()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var elsewhere = await app.Arrange.Restaurant(("Kacchi Biryani", 40_000));
        var asha = app.NewGuestPhone();
        var friday = await asha.StartPlan(star, name: "Friday at Star Kabab", me: "Asha");
        await asha.Pick(friday.Key, new PickRequest(star.Items["Kacchi Biryani"], 2));
        var rafi = await app.JoinedPlan(friday.Key, "Rafi");
        await rafi.Pick(friday.Key, new PickRequest(star.Items["Borhani"], 1));

        // A Plan whose link Asha only opened counts; one for another Restaurant, or one she never opened, doesn't.
        // Reading a Plan isn't opening it: the Guest app's server reads it too, without knowing the phone.
        var lunch = await app.NewGuestPhone().StartPlan(star, name: "Office lunch", me: "Mina");
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await asha.OpenPlanLink(lunch.Key);
        await asha.StartPlan(elsewhere, name: "Somewhere else");
        var notAshas = await app.NewGuestPhone().StartPlan(star, name: "Not Asha's");
        await asha.OpenPlan(notAshas.Key);

        // Only after the Table Code.
        Assert.Equal(HttpStatusCode.Forbidden, (await asha.OpenedPlansResponse(star.TableKey)).StatusCode);

        var code = await app.TableCode(star);
        (await asha.EnterTableCode(star.TableKey, code, "Asha")).EnsureSuccessStatusCode();

        Assert.Equal(
            [new OpenedPlanDto(lunch.Key, "Office lunch", 0, 1), new OpenedPlanDto(friday.Key, "Friday at Star Kabab", 3, 2)],
            await asha.OpenedPlans(star.TableKey));
    }

    [Fact]
    public async Task Choosing_by_Plan_Code_brings_everyones_picks_marked_with_who_picked_them_and_leaves_the_Plan_to_choose_again()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, name: "Friday at Star Kabab", me: "Asha");
        await asha.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 2));
        var rafi = await app.JoinedPlan(plan.Key, "Rafi");
        await rafi.Pick(plan.Key, new PickRequest(star.Items["Borhani"], 1), new PickRequest(star.Items["Kacchi Biryani"], 1));

        // Mina never opened the Plan: a friend reads her its Plan Code, in any case and with spaces.
        var mina = await app.SeatedGuestPhone(star, "Mina");
        var chosen = await mina.ChoosePlan(star.TableKey, $" {plan.Code[..3].ToLowerInvariant()} {plan.Code[3..]} ");

        Assert.Equal("Friday at Star Kabab", chosen.Name);
        Assert.Equal(
            [
                (star.Items["Kacchi Biryani"], 2, "Asha", 42_000L),
                (star.Items["Borhani"], 1, "Rafi", 8_000L),
                (star.Items["Kacchi Biryani"], 1, "Rafi", 42_000L),
            ],
            chosen.Lines.Select(l => (l.MenuItemId, l.Quantity, l.PickedBy, l.UnitPricePoisha)));
        Assert.All(chosen.Lines, l => Assert.Null(l.NotOrderable));
        Assert.Empty(chosen.Changes.Prices);
        Assert.Empty(chosen.Changes.NotOrderable);
        Assert.Empty(chosen.Changes.Removed);

        // The Plan is not used up: it stays on Mina's phone, and anyone at the Table can choose it again.
        Assert.Equal([plan.Key], (await mina.OpenedPlans(star.TableKey)).Select(p => p.Key));
        Assert.Equal(3, (await (await app.SeatedGuestPhone(star, "Asha")).ChoosePlan(star.TableKey, plan.Code)).Lines.Count);
        Assert.Equal(3, (await mina.ChoosePlan(star.TableKey, plan.Key)).Lines.Count);
        Assert.Equal(2, (await asha.OpenPlan(plan.Key)).People.Count);
    }

    [Fact]
    public async Task A_Plan_link_brings_the_Plan_too_but_another_Restaurants_Plan_is_refused_by_link_or_code()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var sultan = await app.Arrange.Restaurant(("Kacchi Biryani", 40_000));
        (await (await app.SignedInStaff(sultan, StaffRole.Owner)).ChangeProfile(new ProfileRequest("Sultan's Dine", "সুলতান'স ডাইন", null, null, null, null)))
            .EnsureSuccessStatusCode();
        var here = await app.NewGuestPhone().StartPlan(star, name: "Here");
        var there = await app.NewGuestPhone().StartPlan(sultan, name: "There");
        var mina = await app.SeatedGuestPhone(star, "Mina");

        Assert.Equal("Here", (await mina.ChoosePlan(star.TableKey, $"https://khaidai.app/p/{here.Key}?from=whatsapp")).Name);

        foreach (var typed in (string[])[there.Code, $"https://khaidai.app/p/{there.Key}"])
        {
            var refused = await mina.ChoosePlanResponse(star.TableKey, typed);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal("That Plan is for Sultan's Dine. It can only be chosen there.", await refused.ProblemDetail());
        }

        var gibberish = await mina.ChoosePlanResponse(star.TableKey, "hello");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, gibberish.StatusCode);
        Assert.Equal("Type the Plan Code or paste the Plan link.", await gibberish.ProblemDetail());

        var gone = await mina.ChoosePlanResponse(star.TableKey, "https://khaidai.app/p/AAAAAAAAAAAAAAAAAAAAAA");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal("No Plan has that link. It may have been deleted.", await gone.ProblemDetail());

        // A phone that hasn't entered the Table Code chooses nothing.
        var outsider = await app.NewGuestPhone().ChoosePlanResponse(star.TableKey, here.Code);
        Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);
    }

    [Fact]
    public async Task What_cant_be_ordered_now_comes_in_disabled_removed_dishes_stay_out_and_the_summary_says_what_changed()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000), ("Firni", 6_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var editor = manager.MenuEditor();
        var breakfast = await editor.AddedCategory("Breakfast", "07:00", "11:00");
        var paratha = await editor.AddedItem(Item(breakfast.Id, "Paratha", 3_000));
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star, me: "Asha");
        await asha.Pick(
            plan.Key,
            new PickRequest(star.Items["Kacchi Biryani"], 2),
            new PickRequest(star.Items["Borhani"], 1),
            new PickRequest(paratha.Id, 4));
        var rafi = await app.JoinedPlan(plan.Key, "Rafi");
        await rafi.Pick(plan.Key, new PickRequest(star.Items["Firni"], 1), new PickRequest(star.Items["Kacchi Biryani"], 1));

        // Changing her picks later keeps the price she picked Kacchi at.
        await app.Arrange.MenuPrice(star, "Kacchi Biryani", 45_000);
        await asha.Pick(
            plan.Key,
            new PickRequest(star.Items["Kacchi Biryani"], 3),
            new PickRequest(star.Items["Borhani"], 1),
            new PickRequest(paratha.Id, 4));

        // At the Table, in the evening: Borhani has sold out, breakfast is over, and Firni is off the Menu.
        app.MoveClockTo(new TimeOnly(19, 0));
        (await manager.MarkSoldOut(star.Items["Borhani"])).EnsureSuccessStatusCode();
        var firni = (await editor.Menu()).Categories.SelectMany(c => c.Items).Single(i => i.Id == star.Items["Firni"]);
        (await editor.UpdateItem(firni.Id, firni.AsRequest() with { Hidden = true })).EnsureSuccessStatusCode();
        var mina = await app.SeatedGuestPhone(star, "Mina");

        var chosen = await mina.ChoosePlan(star.TableKey, plan.Code);

        Assert.Equal(
            [
                ("Kacchi Biryani", 3, "Asha", 45_000L, (string?)null),
                ("Borhani", 1, "Asha", 8_000L, "SoldOut"),
                ("Paratha", 4, "Asha", 3_000L, "OutsideServingHours"),
                ("Kacchi Biryani", 1, "Rafi", 45_000L, null),
            ],
            chosen.Lines.Select(l => (l.Name.En!, l.Quantity, l.PickedBy, l.UnitPricePoisha, l.NotOrderable)));

        // Asha and Rafi both picked Kacchi at ৳420: its new price is listed once.
        Assert.Equal([new PriceChangeDto(new Bilingual("Kacchi Biryani", null), 42_000, 45_000)], chosen.Changes.Prices);
        Assert.Equal(
            [("Borhani", "SoldOut", (string?)null), ("Paratha", "OutsideServingHours", "07:00")],
            chosen.Changes.NotOrderable.Select(u => (u.Name.En!, u.Reason, u.AvailableFrom)));
        Assert.Equal([new RemovedPickDto(new Bilingual("Firni", null), "Rafi", "NotOnMenu")], chosen.Changes.Removed);

        // Disabled lines are never sent: the Kitchen refuses them until they can be ordered again.
        var round = await mina.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Borhani"], 1));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, round.StatusCode);
        (await manager.MarkSoldOut(star.Items["Borhani"], soldOut: false)).EnsureSuccessStatusCode();
        Assert.Null((await mina.ChoosePlan(star.TableKey, plan.Code)).Lines[1].NotOrderable);
    }

    [Fact]
    public async Task Wrong_Plan_Codes_are_limited_like_Table_Codes()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var plan = await app.NewGuestPhone().StartPlan(star);
        var mina = await app.SeatedGuestPhone(star, "Mina");
        var wrong = plan.Code == "AAAAAA" ? "BBBBBB" : "AAAAAA";

        for (var left = 4; left >= 1; left--)
        {
            var refused = await mina.ChoosePlanResponse(star.TableKey, wrong);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.Equal("No Plan here has that Plan Code.", await refused.ProblemDetail());
            Assert.Equal(left, await refused.TriesLeft());
        }

        var locked = await mina.ChoosePlanResponse(star.TableKey, wrong);
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
        Assert.Equal("Too many wrong Plan Codes. Wait 5 minutes or ask a friend for the Plan link.", await locked.ProblemDetail());

        // Even the right code waits, but the link doesn't: it can't be guessed.
        Assert.Equal(HttpStatusCode.Locked, (await mina.ChoosePlanResponse(star.TableKey, plan.Code)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mina.ChoosePlanResponse(star.TableKey, plan.Key)).StatusCode);

        app.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.OK, (await mina.ChoosePlanResponse(star.TableKey, plan.Code)).StatusCode);
    }
}
