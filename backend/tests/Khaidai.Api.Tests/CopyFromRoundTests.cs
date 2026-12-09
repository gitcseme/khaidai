using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Guests reorder from sent Rounds: "+ Me too" on one line, or "Copy &lt;Guest&gt;'s picks to my Cart" for a whole
/// Round, their own included. Copying goes by the Menu as it is now: Voided and Sold Out items are skipped.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class CopyFromRoundTests(KhaidaiApp app)
{
    [Fact]
    public async Task Me_too_copies_one_sent_line_with_its_Options_but_not_its_note()
    {
        var table = await ATableThatOrdered();
        var rafi = await app.SeatedGuestPhone(table.Star, "Rafi");
        var kacchiLine = (await rafi.TableOrder(table.Star.TableKey)).Rounds.Single().Lines[0];

        var copied = await rafi.MeToo(table.Star.TableKey, table.RoundId, kacchiLine.Id).Copied();

        Assert.Equal(
            [(table.Kacchi, 1, (Guid[])[table.Full], (string?)null)],
            copied.Lines.Select(l => (l.MenuItemId, l.Quantity, l.OptionIds!.ToArray(), l.Note)));
        Assert.Empty(copied.Skipped);
    }

    [Fact]
    public async Task Copying_my_own_Round_keeps_quantities_Options_and_notes_and_skips_Voided_and_Sold_Out_items()
    {
        var table = await ATableThatOrdered();
        var kitchen = await app.SignedInStaff(table.Star, StaffRole.Kitchen);
        (await kitchen.StepUp(KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();
        var borhani = (await kitchen.KitchenRounds()).Single().Lines.Single(l => l.Name == "Borhani");
        await kitchen.VoidItem(table.RoundId, borhani.Id, "GuestChangedMind");
        await kitchen.MarkSoldOut(table.Firni);

        var copied = await table.Asha.CopyRound(table.Star.TableKey, table.RoundId).Copied();

        Assert.Equal(
            [(table.Kacchi, 2, (Guid[])[table.Full], "less oil")],
            copied.Lines.Select(l => (l.MenuItemId, l.Quantity, l.OptionIds!.ToArray(), l.Note)));
        Assert.Equal(
            [("Borhani", "Voided"), ("Firni", "SoldOut")],
            copied.Skipped.Select(s => (s.Name.En, s.Reason)));
    }

    [Fact]
    public async Task A_Menu_Item_Hidden_since_or_whose_Option_is_gone_is_skipped_as_not_orderable()
    {
        var table = await ATableThatOrdered();
        var kacchi = (await table.Editor.Menu()).Categories.SelectMany(c => c.Items).Single(i => i.Id == table.Kacchi);
        var portion = kacchi.Group("Portion");
        await table.Editor.UpdateItem(kacchi.Id, kacchi.AsRequest() with
        {
            OptionGroups = [portion.AsRequest() with { Options = [.. portion.AsRequest().Options.Where(o => o.Id != table.Full)] }],
        });
        var firni = (await table.Editor.Menu()).Categories.SelectMany(c => c.Items).Single(i => i.Id == table.Firni);
        await table.Editor.UpdateItem(firni.Id, firni.AsRequest() with { Hidden = true });

        var copied = await table.Asha.CopyRound(table.Star.TableKey, table.RoundId).Copied();

        Assert.Equal([table.Borhani], copied.Lines.Select(l => l.MenuItemId));
        Assert.Equal(
            [("Kacchi Biryani", "NotOrderable"), ("Firni", "NotOrderable")],
            copied.Skipped.Select(s => (s.Name.En, s.Reason)));
    }

    [Fact]
    public async Task Me_too_on_a_Voided_line_copies_nothing_and_says_why()
    {
        var table = await ATableThatOrdered();
        var kitchen = await app.SignedInStaff(table.Star, StaffRole.Kitchen);
        (await kitchen.StepUp(KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();
        var line = (await kitchen.KitchenRounds()).Single().Lines[0];
        await kitchen.VoidItem(table.RoundId, line.Id, "WrongItem");

        var copied = await table.Asha.MeToo(table.Star.TableKey, table.RoundId, line.Id).Copied();

        Assert.Empty(copied.Lines);
        Assert.Equal([("Kacchi Biryani", "Voided")], copied.Skipped.Select(s => (s.Name.En, s.Reason)));
    }

    [Fact]
    public async Task A_Round_Staff_sent_for_the_Table_is_copied_like_any_other()
    {
        var table = await ATableThatOrdered();
        var waiter = await app.SignedInStaff(table.Star, StaffRole.Waiter);
        var staffRound = Guid.NewGuid();
        (await waiter.SendRoundForGuests(await waiter.TableId(table.Star), staffRound, new LineRequest(table.Borhani, 3)))
            .EnsureSuccessStatusCode();

        var copied = await table.Asha.CopyRound(table.Star.TableKey, staffRound).Copied();

        Assert.Equal([(table.Borhani, 3)], copied.Lines.Select(l => (l.MenuItemId, l.Quantity)));
    }

    [Fact]
    public async Task Only_a_phone_seated_at_the_Table_copies_and_only_its_own_Tables_received_Rounds()
    {
        var table = await ATableThatOrdered();
        var stranger = app.NewGuestPhone();
        var line = (await table.Asha.TableOrder(table.Star.TableKey)).Rounds.Single().Lines[0];

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.CopyRound(table.Star.TableKey, table.RoundId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.MeToo(table.Star.TableKey, table.RoundId, line.Id)).StatusCode);

        // A Round the kitchen never received, and a line that isn't the Round's, aren't there to copy.
        Assert.Equal(HttpStatusCode.NotFound, (await table.Asha.CopyRound(table.Star.TableKey, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await table.Asha.MeToo(table.Star.TableKey, table.RoundId, Guid.NewGuid())).StatusCode);

        // Another Restaurant's Round isn't either.
        var other = await ATableThatOrdered();
        Assert.Equal(HttpStatusCode.NotFound, (await table.Asha.CopyRound(table.Star.TableKey, other.RoundId)).StatusCode);
    }

    /// <summary>
    /// Asha's Round at a Table: 2× Kacchi Biryani, Full, "less oil"; 1× Borhani; 1× Firni. The Manager's Menu
    /// editor is open.
    /// </summary>
    private async Task<OrderedTable> ATableThatOrdered()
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
                    [
                        new OptionRequest(null, new Bilingual("Half", null), 0),
                        new OptionRequest(null, new Bilingual("Full", null), 20_000),
                    ]),
            ],
        });
        var borhani = await editor.AddedItem(Item(mains.Id, "Borhani", 8_000));
        var firni = await editor.AddedItem(Item(mains.Id, "Firni", 6_000));
        var full = kacchi.Group("Portion").Option("Full").Id;

        var asha = await app.SeatedGuestPhone(star, "Asha");
        var roundId = Guid.NewGuid();
        (await asha.SendRound(
                star.TableKey,
                roundId,
                new LineRequest(kacchi.Id, 2, [full], "less oil"),
                new LineRequest(borhani.Id, 1),
                new LineRequest(firni.Id, 1)))
            .EnsureSuccessStatusCode();

        return new OrderedTable(star, editor, asha, roundId, kacchi.Id, full, borhani.Id, firni.Id);
    }

    private sealed record OrderedTable(
        SeededRestaurant Star,
        MenuEditor Editor,
        GuestPhone Asha,
        Guid RoundId,
        Guid Kacchi,
        Guid Full,
        Guid Borhani,
        Guid Firni);
}
