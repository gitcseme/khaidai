using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// The Kitchen works each Round through its statuses: Accept with an ETA, change the ETA, Ready. Guests follow it
/// on every phone at the Table: Waiting for kitchen → Cooking · ~N min → Ready.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class KitchenProgressTests(KhaidaiApp app)
{
    [Fact]
    public async Task Kitchen_Accepts_a_Round_with_an_ETA_and_every_phone_at_the_Table_sees_it_cooking()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        var accepted = await kitchen.Accept(roundId, etaMinutes: 15);

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal(("Cooking", 15, 15 * 60), (round.Status, round.EtaMinutes, round.ReadyInSeconds));

        var queued = Assert.Single(await kitchen.KitchenRounds());
        Assert.Equal(("Cooking", 15, "Asha"), (queued.Status, queued.EtaMinutes, queued.By));
    }

    [Fact]
    public async Task The_Table_is_told_live_when_the_Kitchen_Accepts_and_the_Kitchen_screens_too()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        await using var table = await asha.OpenTableScreen(app, star.TableKey);
        var device = await app.SignedInStaff(star, StaffRole.Kitchen);
        await using var screen = await app.OpenKitchenScreen(device);

        await device.Accept(roundId, etaMinutes: 10);

        Assert.Equal("table.order", await table.NextHint());
        Assert.Equal("kitchen.rounds", await screen.NextHint());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(60)]
    public async Task An_ETA_is_one_of_the_presets(int etaMinutes)
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        var refused = await kitchen.Accept(roundId, etaMinutes);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("An ETA is 10, 15, 20, 30 or 45 minutes.", await refused.ProblemDetail());
        Assert.Equal("WaitingForKitchen", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
    }

    [Fact]
    public async Task A_Round_is_Accepted_once_even_from_two_Kitchen_screens()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var tablet = await app.SignedInStaff(star, StaffRole.Kitchen);
        var phone = await app.SignedInStaff(star, StaffRole.Kitchen);

        var answers = await Task.WhenAll(tablet.Accept(roundId, 10), phone.Accept(roundId, 20));

        Assert.Equal(
            [HttpStatusCode.NoContent, HttpStatusCode.Conflict],
            answers.Select(a => a.StatusCode).Order());
    }

    [Fact]
    public async Task A_changed_ETA_counts_down_afresh_and_the_Guest_sees_it()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.Accept(roundId, etaMinutes: 15);
        app.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(10 * 60, Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).ReadyInSeconds);

        var changed = await kitchen.ChangeEta(roundId, etaMinutes: 20);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal(("Cooking", 20, 20 * 60), (round.Status, round.EtaMinutes, round.ReadyInSeconds));
    }

    [Fact]
    public async Task Kitchen_marks_a_cooking_Round_Ready_and_the_Guest_sees_it()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.Accept(roundId, etaMinutes: 15);

        var ready = await kitchen.MarkReady(roundId);

        Assert.Equal(HttpStatusCode.NoContent, ready.StatusCode);
        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal(("Ready", (int?)null, (int?)null), (round.Status, round.EtaMinutes, round.ReadyInSeconds));
    }

    [Fact]
    public async Task Only_a_cooking_Round_gets_a_new_ETA_or_goes_Ready()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);

        var early = await kitchen.MarkReady(roundId);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal("Accept this Round first.", await early.ProblemDetail());
        Assert.Equal(HttpStatusCode.Conflict, (await kitchen.ChangeEta(roundId, 20)).StatusCode);

        await kitchen.Accept(roundId, 15);
        await kitchen.MarkReady(roundId);

        var late = await kitchen.ChangeEta(roundId, 20);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("This Round is Ready already.", await late.ProblemDetail());
        Assert.Equal(HttpStatusCode.Conflict, (await kitchen.MarkReady(roundId)).StatusCode);
    }

    [Fact]
    public async Task Kitchen_undoes_an_Accept_within_10_seconds_and_the_Round_waits_again()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.Accept(roundId, etaMinutes: 15);
        app.Clock.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(new KitchenUndoDto("Accepted", 6), Assert.Single(await kitchen.KitchenRounds()).Undo);

        var undone = await kitchen.Undo(roundId);

        Assert.Equal(HttpStatusCode.NoContent, undone.StatusCode);
        Assert.Equal("WaitingForKitchen", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
        Assert.Null(Assert.Single(await kitchen.KitchenRounds()).Undo);
    }

    [Fact]
    public async Task Undoing_an_ETA_change_brings_back_the_ETA_before_it_and_undoing_Ready_cooks_again()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        await kitchen.Accept(roundId, etaMinutes: 15);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await kitchen.ChangeEta(roundId, etaMinutes: 30);

        await kitchen.Undo(roundId);

        var round = Assert.Single((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Equal(("Cooking", 15, 14 * 60), (round.Status, round.EtaMinutes, round.ReadyInSeconds));

        await kitchen.MarkReady(roundId);
        await kitchen.Undo(roundId);

        Assert.Equal("Cooking", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
    }

    [Fact]
    public async Task After_about_10_seconds_only_a_Manager_undoes()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        await kitchen.Accept(roundId, etaMinutes: 15);
        await kitchen.MarkReady(roundId);
        app.Clock.Advance(TimeSpan.FromSeconds(11));

        Assert.Null(Assert.Single(await kitchen.KitchenRounds()).Undo);
        var refused = await kitchen.Undo(roundId);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("It's too late to undo. Ask a Manager.", await refused.ProblemDetail());

        Assert.Equal(new KitchenUndoDto("Ready", null), Assert.Single(await manager.KitchenRounds()).Undo);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.Undo(roundId)).StatusCode);
        Assert.Equal("Cooking", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
    }

    [Fact]
    public async Task There_is_nothing_to_undo_on_a_Round_still_waiting()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var refused = await manager.Undo(roundId);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("There is nothing to undo.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task Kitchen_Voids_a_whole_Round_before_Accepting_it_with_a_reason_and_its_PIN()
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await KitchenStaffWith(star, "4821");
        await using var table = await asha.OpenTableScreen(app, star.TableKey);

        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.VoidRound(roundId, "MistakenOrPrank")).StatusCode);

        (await kitchen.StepUp("4821")).EnsureSuccessStatusCode();
        var voided = await kitchen.VoidRound(roundId, "MistakenOrPrank");

        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        Assert.Equal("table.order", await table.NextHint());
        Assert.Equal("Voided", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
        var queued = Assert.Single(await kitchen.KitchenRounds());
        Assert.Equal(("Voided", "MistakenOrPrank"), (queued.Status, queued.VoidReason));

        var again = await kitchen.Accept(roundId, 15);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("This Round was Voided.", await again.ProblemDetail());
    }

    [Fact]
    public async Task A_Round_is_Voided_whole_only_before_it_is_Accepted()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await KitchenStaffWith(star, "4821");
        await kitchen.Accept(roundId, 15);
        await kitchen.StepUp("4821");

        var refused = await kitchen.VoidRound(roundId, "GuestChangedMind");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("A whole Round is Voided only before it is Accepted.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task A_Void_needs_a_reason_from_the_list()
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var kitchen = await KitchenStaffWith(star, "4821");
        await kitchen.StepUp("4821");

        var refused = await kitchen.VoidRound(roundId, "Because");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(
            "Pick a reason: Sold out, Guest changed mind, Wrong item, Mistaken or prank Round, or Other.",
            await refused.ProblemDetail());
    }

    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Waiters_and_Cashiers_dont_work_the_Kitchen_queue(StaffRole role)
    {
        var (star, _, roundId) = await ARoundWaitingForKitchen();
        var device = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await device.Accept(roundId, 15)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await device.Undo(roundId)).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Managers_and_Owners_cover_the_Kitchen(StaffRole role)
    {
        var (star, asha, roundId) = await ARoundWaitingForKitchen();
        var device = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.NoContent, (await device.Accept(roundId, 20)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await device.ChangeEta(roundId, 30)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await device.MarkReady(roundId)).StatusCode);
        Assert.Equal("Ready", Assert.Single((await asha.TableOrder(star.TableKey)).Rounds).Status);
    }

    [Fact]
    public async Task Another_Restaurants_Round_is_not_found()
    {
        var (_, _, roundId) = await ARoundWaitingForKitchen();
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherKitchen = await app.SignedInStaff(other, StaffRole.Kitchen);

        Assert.Equal(HttpStatusCode.NotFound, (await otherKitchen.Accept(roundId, 15)).StatusCode);
    }

    private async Task<StaffDevice> KitchenStaffWith(SeededRestaurant star, string pin)
    {
        var staff = await app.Staff(star, "Rina", pin, StaffRole.Kitchen);
        var device = app.NewStaffDevice();
        (await device.SignIn(staff.Phone, pin)).EnsureSuccessStatusCode();

        return device;
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, Guid RoundId)> ARoundWaitingForKitchen()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var roundId = Guid.NewGuid();
        (await asha.SendRound(star.TableKey, roundId, new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();

        return (star, asha, roundId);
    }
}
