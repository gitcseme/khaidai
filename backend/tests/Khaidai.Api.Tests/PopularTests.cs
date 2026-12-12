using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Popular is worked out every hour from the past 7 days of paid Orders: a Menu Item's score is the number of
/// distinct paid Orders with a line of it that wasn't Voided. The top 5 with at least 5 Orders each are Popular.
/// Tests move the clock and run the due jobs instead of waiting.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class PopularTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Menu_Item_in_5_paid_Orders_is_Popular_and_one_in_4_is_not()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);

        await cashier.PaidOrders(tableId, 4, Line(star, "Kacchi Biryani"), Line(star, "Borhani"));
        await cashier.PaidOrders(tableId, 1, Line(star, "Kacchi Biryani"));
        await app.RunDueJobs();

        Assert.Equal(["Kacchi Biryani"], await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task An_Order_counts_once_however_many_of_the_Menu_Item_it_has()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);

        // Four Orders, each with two lines of it, one of them for three, and a second Round of it too.
        for (var i = 0; i < 4; i++)
        {
            await manager.Ordered(tableId, Line(star, "Kacchi Biryani", 3), Line(star, "Kacchi Biryani"));
            await manager.Ordered(tableId, Line(star, "Kacchi Biryani"));
            await manager.PaidInFull(tableId);
        }

        await app.RunDueJobs();

        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task A_Voided_item_or_a_Voided_Round_doesnt_count()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        await manager.PaidOrders(tableId, 4, Line(star, "Kacchi Biryani"));

        // A fifth Order where Staff Voided the item.
        await manager.Ordered(tableId, Line(star, "Kacchi Biryani"), Line(star, "Borhani"));
        var withVoidedItem = (await manager.TableOrder(tableId)).Rounds.Single();
        var kacchi = withVoidedItem.Lines.Single(l => l.Name == "Kacchi Biryani");
        var cashier = await (await app.SignedInStaff(star, StaffRole.Cashier)).SteppedUp();
        (await cashier.VoidItem(withVoidedItem.Id, kacchi.Id, "GuestChangedMind")).EnsureSuccessStatusCode();
        await manager.PaidInFull(tableId);
        await app.RunDueJobs();
        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));

        // Another, where the Kitchen Voided the whole Round with it.
        await manager.Ordered(tableId, Line(star, "Borhani"));
        await manager.Ordered(tableId, Line(star, "Kacchi Biryani"));
        var voidedRound = (await manager.TableOrder(tableId)).Rounds.Single(r => r.Lines.Single().Name == "Kacchi Biryani");
        var kitchen = await (await app.SignedInStaff(star, StaffRole.Kitchen)).SteppedUp();
        (await kitchen.VoidRound(voidedRound.Id, "MistakenOrPrank")).EnsureSuccessStatusCode();
        await manager.PaidInFull(tableId);
        await app.RunDueJobs();
        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task A_Cleared_Order_or_one_not_paid_yet_doesnt_count()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        await manager.PaidOrders(tableId, 4, Line(star, "Kacchi Biryani"));

        await manager.Ordered(tableId, Line(star, "Kacchi Biryani"));
        (await (await manager.SteppedUp()).ClearTable(tableId, "Walk-out")).EnsureSuccessStatusCode();

        // Still open, at another Table.
        var patio = (await manager.AddedTable("Patio")).Id;
        await manager.Ordered(patio, Line(star, "Kacchi Biryani"));

        await app.RunDueJobs();
        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));

        // Once that one is paid, it makes five.
        await manager.PaidInFull(patio);
        await app.RunDueJobs();
        Assert.Equal(["Kacchi Biryani"], await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task Picks_in_a_Plan_dont_count()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await manager.PaidOrders(await manager.TableId(star), 4, Line(star, "Kacchi Biryani"));

        // Five people pick it in a Plan for their visit.
        var asha = app.NewGuestPhone();
        var plan = await asha.StartPlan(star);
        await asha.Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        for (var i = 2; i <= 5; i++)
        {
            await (await app.JoinedPlan(plan.Key, $"Person {i}")).Pick(plan.Key, new PickRequest(star.Items["Kacchi Biryani"], 1));
        }

        await app.RunDueJobs();

        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task Paid_Orders_count_for_7_days_and_then_drop_out()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        await manager.PaidOrders(tableId, 5, Line(star, "Kacchi Biryani"));

        app.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await app.RunDueJobs();
        Assert.Equal(["Kacchi Biryani"], await app.NewGuestPhone().PopularAt(star.TableKey));

        app.Clock.Advance(TimeSpan.FromMinutes(2));
        await app.RunDueJobs();
        Assert.Empty(await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task Only_the_top_5_are_Popular()
    {
        var dishes = new[] { "Kacchi Biryani", "Borhani", "Firni", "Shami Kabab", "Naan", "Lassi" };
        var star = await app.Arrange.Restaurant(dishes.Select(d => (d, 10_000L)).ToArray());
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);

        // Kacchi Biryani is in 10 Orders, Borhani in 9 and so on down to Lassi in 5.
        for (var order = 0; order < 10; order++)
        {
            var lines = dishes.Where((_, i) => order < 10 - i).Select(d => Line(star, d)).ToArray();
            await manager.PaidOrders(tableId, 1, lines);
        }

        await app.RunDueJobs();

        Assert.Equal(dishes[..5], await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task A_Hidden_Menu_Item_never_takes_a_place()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var editor = manager.MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var dishes = new[] { "Kacchi Biryani", "Borhani", "Firni", "Shami Kabab", "Naan", "Lassi" };
        var ids = new List<Guid>();
        foreach (var dish in dishes)
        {
            ids.Add((await editor.AddedItem(Item(mains.Id, dish, 10_000))).Id);
        }

        var tableId = await manager.TableId(star);
        for (var order = 0; order < 10; order++)
        {
            var lines = ids.Where((_, i) => order < 10 - i).Select(id => new LineRequest(id, 1)).ToArray();
            await manager.PaidOrders(tableId, 1, lines);
        }

        // The most ordered is taken off the Menu, so the sixth takes its place.
        (await editor.UpdateItem(ids[0], Item(mains.Id, dishes[0], 10_000) with { Hidden = true }))
            .EnsureSuccessStatusCode();
        await app.RunDueJobs();

        Assert.Equal(dishes[1..], await app.NewGuestPhone().PopularAt(star.TableKey));
    }

    [Fact]
    public async Task A_Sold_Out_Menu_Item_keeps_its_badge_and_the_public_page_shows_it_too()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        await manager.PaidOrders(tableId, 5, Line(star, "Kacchi Biryani"));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        (await kitchen.MarkSoldOut(star.Items["Kacchi Biryani"])).EnsureSuccessStatusCode();

        await app.RunDueJobs();

        var atTheTable = Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items);
        Assert.True(atTheTable.Popular);
        Assert.True(atTheTable.SoldOut);
        var fromADistance = Assert.Single((await app.NewGuestPhone().PublicPage(star.Slug)).Categories.Single().Items);
        Assert.True(fromADistance.Popular);
    }

    [Fact]
    public async Task The_finder_shows_each_Restaurants_top_Popular_Menu_Item()
    {
        var area = await (await app.SignedInAdmin())
            .AddedArea($"City {Guid.NewGuid():N}"[..14], "শহর", "Dhanmondi", "ধানমন্ডি");
        var star = await app.Arrange.Restaurant();
        var quiet = await app.Arrange.Restaurant(("Plain Rice", 5_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await manager.ChangedProfile(new ProfileRequest("Star Kabab", "স্টার কাবাব", area.Id, null, null, null));
        await (await app.SignedInStaff(quiet, StaffRole.Owner))
            .ChangedProfile(new ProfileRequest("Quiet Corner", "কোয়াইট কর্নার", area.Id, null, null, null));

        var editor = manager.MenuEditor();
        var mains = await editor.AddedCategory("Mains");
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000) with
        {
            Name = new Bilingual("Kacchi Biryani", "কাচ্চি বিরিয়ানি"),
        });
        var borhani = await editor.AddedItem(Item(mains.Id, "Borhani", 8_000));
        var tableId = await manager.TableId(star);
        await manager.PaidOrders(tableId, 5, new LineRequest(kacchi.Id, 1), new LineRequest(borhani.Id, 1));
        await manager.PaidOrders(tableId, 1, new LineRequest(kacchi.Id, 1));
        await app.RunDueJobs();

        var found = await app.NewGuestPhone().Find(areaId: area.Id);

        Assert.Equal(
            [("Quiet Corner", null), ("Star Kabab", new Bilingual("Kacchi Biryani", "কাচ্চি বিরিয়ানি"))],
            found.Select(r => (r.Name.En!, r.TopPopularMenuItem)));

        // Taken off the Menu, it stops showing straight away: the next one does.
        (await editor.UpdateItem(kacchi.Id, Item(mains.Id, "Kacchi Biryani", 42_000) with { Hidden = true }))
            .EnsureSuccessStatusCode();
        var afterHiding = await app.NewGuestPhone().Find("Star", area.Id);
        Assert.Equal(new Bilingual("Borhani", null), Assert.Single(afterHiding).TopPopularMenuItem);
    }

    private static LineRequest Line(SeededRestaurant restaurant, string item, int quantity = 1) =>
        new(restaurant.Items[item], quantity);
}
