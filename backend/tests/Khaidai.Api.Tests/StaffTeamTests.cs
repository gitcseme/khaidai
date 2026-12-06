using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class StaffTeamTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_adds_a_Waiter_who_claims_the_account_by_choosing_a_PIN()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var phone = Phones.New();

        var response = await manager.AddStaff("Jamal", phone, StaffRole.Waiter);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var jamal = Assert.Single(await manager.Team(), m => m.Name == "Jamal");
        Assert.Equal((phone, true, "Waiting"), (jamal.Phone, jamal.Active, jamal.Pin));
        Assert.Equal(["Waiter"], jamal.Roles);
        Assert.Equal(app.Clock.GetUtcNow() + TimeSpan.FromHours(24), jamal.ClaimableUntil);

        var jamalsPhone = app.NewStaffDevice();
        Assert.Equal(HttpStatusCode.OK, (await jamalsPhone.ChoosePin(phone, "4821")).StatusCode);
        Assert.Equal(["Waiter"], (await jamalsPhone.Me()).Roles);
        Assert.Equal("Chosen", (await manager.Member(jamal.Id)).Pin);
    }

    [Fact]
    public async Task A_Staff_member_can_hold_several_Roles()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var rina = await manager.AddedStaff("Rina", Phones.New(), StaffRole.Kitchen, StaffRole.Waiter, StaffRole.Cashier);

        Assert.Equal(["Kitchen", "Waiter", "Cashier"], rina.Roles);
    }

    [Theory]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Only_an_Owner_adds_Managers_and_Owners(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var byManager = await manager.AddStaff("Salma", Phones.New(), StaffRole.Waiter, role);
        var byOwner = await owner.AddStaff("Salma", Phones.New(), StaffRole.Waiter, role);

        Assert.Equal(HttpStatusCode.Forbidden, byManager.StatusCode);
        Assert.Equal("Only an Owner manages Managers and Owners.", await byManager.ProblemDetail());
        Assert.Equal(HttpStatusCode.Created, byOwner.StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Kitchen_Waiter_and_Cashier_Staff_dont_manage_the_team(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var device = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await device.TeamResponse()).StatusCode);
        var added = await device.AddStaff("Jamal", Phones.New(), StaffRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, added.StatusCode);
    }

    [Fact]
    public async Task Nobody_reaches_the_team_without_signing_in()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.NewStaffDevice().TeamResponse()).StatusCode);
    }

    [Fact]
    public async Task A_new_Staff_member_needs_a_name_a_mobile_number_and_a_Role()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var noName = await manager.AddStaff(" ", Phones.New(), StaffRole.Waiter);
        var noMobile = await manager.AddStaff("Jamal", "1234", StaffRole.Waiter);
        var noRole = await manager.AddStaff("Jamal", Phones.New());
        var unknownRole = await manager.Http.PostAsJsonAsync(
            TeamScreen.TeamPath,
            new AddStaffRequest("Jamal", Phones.New(), ["Chef"]));
        var roleByNumber = await manager.Http.PostAsJsonAsync(
            TeamScreen.TeamPath,
            new AddStaffRequest("Jamal", Phones.New(), ["4"]));

        Assert.All(
            [noName, noMobile, noRole, unknownRole, roleByNumber],
            r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode));
    }

    [Fact]
    public async Task A_phone_number_already_Staff_at_any_Restaurant_cant_be_added_again()
    {
        var star = await app.Arrange.Restaurant();
        var moon = await app.Arrange.Restaurant();
        var phone = Phones.New();
        await (await app.SignedInStaff(moon, StaffRole.Manager)).AddedStaff("Jamal", phone, StaffRole.Waiter);
        var starManager = await app.SignedInStaff(star, StaffRole.Manager);

        var response = await starManager.AddStaff("Jamal", phone, StaffRole.Waiter);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Someone_not_on_the_Team_is_just_not_found()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var response = await manager.ClearPin(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task The_Team_screen_and_the_back_office_refuse_a_taken_phone_number_in_the_same_words()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var admin = await app.SignedInAdmin();

        var onTheTeam = await manager.AddStaff("Jamal", star.OwnerPhone, StaffRole.Waiter);
        var asAnOwner = await admin.CreateRestaurant($"moon-{Guid.NewGuid():N}"[..20], "Jamal", star.OwnerPhone);

        Assert.Equal([HttpStatusCode.Conflict, HttpStatusCode.Conflict], [onTheTeam.StatusCode, asAnOwner.StatusCode]);
        const string Taken = "That phone number already signs in a Staff member, here or at another Restaurant.";
        Assert.Equal(Taken, await onTheTeam.ProblemDetail());
        Assert.Equal(Taken, await asAnOwner.ProblemDetail());
    }

    [Fact]
    public async Task The_Team_screen_and_the_back_office_ask_for_a_mobile_number()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var admin = await app.SignedInAdmin();

        var onTheTeam = await manager.AddStaff("Jamal", "1234", StaffRole.Waiter);
        var asAnOwner = await admin.CreateRestaurant($"moon-{Guid.NewGuid():N}"[..20], "Jamal", "1234");

        Assert.Equal(
            "A Staff member needs a Bangladeshi mobile number, like 01712345678.",
            await onTheTeam.ProblemDetail());
        Assert.Equal("The Owner needs a Bangladeshi mobile number, like 01712345678.", await asAnOwner.ProblemDetail());
    }

    [Fact]
    public async Task Clearing_a_forgotten_PIN_signs_them_out_and_lets_them_choose_a_new_one_within_24_hours()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, jamalsPhone) = await SignedInMember(manager, StaffRole.Waiter);

        var response = await manager.ClearPin(jamal.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await jamalsPhone.MeResponse()).StatusCode);
        Assert.Equal("Waiting", (await manager.Member(jamal.Id)).Pin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.NewStaffDevice().SignIn(jamal.Phone, Pin)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.NewStaffDevice().ChoosePin(jamal.Phone, "9137")).StatusCode);
    }

    [Fact]
    public async Task Managers_and_Owners_see_who_is_locked_out_and_clearing_the_PIN_unlocks_them()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(manager, StaffRole.Waiter);
        var stranger = app.NewStaffDevice();

        await GuessWrong(stranger, jamal.Phone, times: 5);
        Assert.Equal(app.Clock.GetUtcNow() + TimeSpan.FromMinutes(5), (await manager.Member(jamal.Id)).LockedUntil);

        app.Clock.Advance(TimeSpan.FromMinutes(5));
        await GuessWrong(stranger, jamal.Phone, times: 5);
        app.Clock.Advance(TimeSpan.FromMinutes(5));
        await GuessWrong(stranger, jamal.Phone, times: 5);
        var locked = await manager.Member(jamal.Id);
        Assert.Equal((null, true), (locked.LockedUntil, locked.LockedUntilPinCleared));

        (await manager.ClearPin(jamal.Id)).EnsureSuccessStatusCode();

        Assert.False((await manager.Member(jamal.Id)).LockedUntilPinCleared);
        Assert.Equal(HttpStatusCode.OK, (await app.NewStaffDevice().ChoosePin(jamal.Phone, "9137")).StatusCode);
    }

    [Fact]
    public async Task Only_an_Owner_clears_the_PIN_of_a_Manager_or_Owner()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (salma, _) = await SignedInMember(owner, StaffRole.Manager);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.ClearPin(salma.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.ClearPin(salma.Id)).StatusCode);
    }

    [Fact]
    public async Task Deactivating_a_Staff_member_signs_them_out_for_good_but_keeps_them_and_their_history()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, jamalsPhone) = await SignedInMember(manager, StaffRole.Waiter);

        var response = await manager.Deactivate(jamal.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await jamalsPhone.MeResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.NewStaffDevice().SignIn(jamal.Phone, Pin)).StatusCode);
        var kept = await manager.Member(jamal.Id);
        Assert.Equal(("Jamal", false), (kept.Name, kept.Active));
        Assert.Equal(["Waiter"], kept.Roles);
    }

    [Fact]
    public async Task A_deactivated_Staff_member_keeps_their_phone_number_and_can_be_reactivated()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(manager, StaffRole.Waiter);
        (await manager.Deactivate(jamal.Id)).EnsureSuccessStatusCode();

        var addedAgain = await manager.AddStaff("Jamal", jamal.Phone, StaffRole.Waiter);
        var choseWhileDeactivated = await app.NewStaffDevice().ChoosePin(jamal.Phone, "9137");
        var reactivated = await manager.Reactivate(jamal.Id);

        Assert.Equal(HttpStatusCode.Conflict, addedAgain.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, choseWhileDeactivated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reactivated.StatusCode);
        var back = await manager.Member(jamal.Id);
        Assert.Equal((true, "Waiting"), (back.Active, back.Pin));
        Assert.Equal(HttpStatusCode.OK, (await app.NewStaffDevice().ChoosePin(jamal.Phone, "9137")).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_Staff_members_PIN_and_Roles_stay_as_they_are_until_they_are_reactivated()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(manager, StaffRole.Waiter);
        (await manager.Deactivate(jamal.Id)).EnsureSuccessStatusCode();

        var clearPin = await manager.ClearPin(jamal.Id);
        var changeRoles = await manager.ChangeRoles(jamal.Id, StaffRole.Kitchen);

        Assert.Equal(HttpStatusCode.Conflict, clearPin.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, changeRoles.StatusCode);
        Assert.Equal("They are deactivated. Reactivate them first.", await clearPin.ProblemDetail());
        Assert.Equal(["Waiter"], (await manager.Member(jamal.Id)).Roles);
    }

    [Fact]
    public async Task Only_an_Owner_deactivates_Managers_and_Owners()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (salma, _) = await SignedInMember(owner, StaffRole.Manager);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.Deactivate(salma.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Deactivate(salma.Id)).StatusCode);
    }

    [Fact]
    public async Task The_last_active_Owner_cant_be_deactivated()
    {
        var star = await app.Arrange.Restaurant();
        var karim = await app.SignedInStaff(star, StaffRole.Owner);
        var karimsId = (await karim.Team()).Single(m => m.Roles.Contains("Owner")).Id;

        var alone = await karim.Deactivate(karimsId);
        await karim.AddedStaff("Salma", Phones.New(), StaffRole.Owner);
        var withAnotherOwner = await karim.Deactivate(karimsId);

        Assert.Equal(HttpStatusCode.Conflict, alone.StatusCode);
        Assert.Equal(
            "The Restaurant needs an active Owner. Add another Owner first.",
            await alone.ProblemDetail());
        Assert.Equal(HttpStatusCode.OK, withAnotherOwner.StatusCode);
    }

    [Fact]
    public async Task Two_Owners_deactivating_each_other_at_once_still_leave_an_Owner()
    {
        var star = await app.Arrange.Restaurant();
        var karim = await app.SignedInStaff(star, StaffRole.Owner);
        var karimsId = (await karim.Team()).Single(m => m.Roles.Contains("Owner")).Id;
        var (salma, salmasPhone) = await SignedInMember(karim, StaffRole.Owner);

        var responses = await Task.WhenAll(karim.Deactivate(salma.Id), salmasPhone.Deactivate(karimsId));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict],
            responses.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task A_Manager_changes_a_Staff_members_Roles_and_they_count_at_once()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, jamalsPhone) = await SignedInMember(manager, StaffRole.Waiter);
        Assert.Equal(HttpStatusCode.Forbidden, (await jamalsPhone.KitchenRoundsResponse()).StatusCode);
        Assert.Equal(
            ["TableCodesAndMessages", "WaiterCalls", "SubmitRoundsForGuests"],
            (await jamalsPhone.Me()).Permissions);

        var response = await manager.ChangeRoles(jamal.Id, StaffRole.Kitchen, StaffRole.Waiter);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Kitchen", "Waiter"], (await manager.Member(jamal.Id)).Roles);
        Assert.Equal(HttpStatusCode.OK, (await jamalsPhone.KitchenRoundsResponse()).StatusCode);
        Assert.Equal(
            ["Kitchen", "VoidItems", "TableCodesAndMessages", "WaiterCalls", "SubmitRoundsForGuests"],
            (await jamalsPhone.Me()).Permissions);
    }

    [Fact]
    public async Task The_Team_tells_whoever_looks_at_it_whom_they_may_manage()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(owner, StaffRole.Waiter);

        var managerSees = (await manager.Team()).ToDictionary(m => m.Roles[0], m => m.CanManage);
        var ownerSees = (await owner.Team()).ToDictionary(m => m.Roles[0], m => m.CanManage);

        Assert.Equal(
            new Dictionary<string, bool> { ["Owner"] = false, ["Manager"] = false, ["Waiter"] = true },
            managerSees);
        Assert.Equal(
            new Dictionary<string, bool> { ["Owner"] = true, ["Manager"] = true, ["Waiter"] = true },
            ownerSees);
        Assert.True((await manager.Member(jamal.Id)).CanManage);
    }

    [Fact]
    public async Task A_Manager_cant_make_anyone_a_Manager_or_Owner_nor_change_a_Managers_Roles()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(manager, StaffRole.Waiter);
        var (salma, _) = await SignedInMember(owner, StaffRole.Manager);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.ChangeRoles(jamal.Id, StaffRole.Manager)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.ChangeRoles(salma.Id, StaffRole.Waiter)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.ChangeRoles(jamal.Id, StaffRole.Manager)).StatusCode);
    }

    [Fact]
    public async Task The_last_active_Owner_keeps_the_Owner_Role()
    {
        var star = await app.Arrange.Restaurant();
        var karim = await app.SignedInStaff(star, StaffRole.Owner);
        var karimsId = (await karim.Team()).Single(m => m.Roles.Contains("Owner")).Id;

        var response = await karim.ChangeRoles(karimsId, StaffRole.Manager);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(["Owner"], (await karim.Member(karimsId)).Roles);
    }

    [Fact]
    public async Task A_Staff_member_keeps_at_least_one_Role()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var (jamal, _) = await SignedInMember(manager, StaffRole.Waiter);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await manager.ChangeRoles(jamal.Id)).StatusCode);
    }

    private const string Pin = "4821";

    /// <summary>Adds a Staff member on the Team screen; they choose <see cref="Pin"/> on their own device.</summary>
    private async Task<(TeamMemberDto Member, StaffDevice Device)> SignedInMember(
        StaffDevice manager,
        params StaffRole[] roles)
    {
        var member = await manager.AddedStaff("Jamal", Phones.New(), roles);
        var device = app.NewStaffDevice();
        (await device.ChoosePin(member.Phone, Pin)).EnsureSuccessStatusCode();

        return (member, device);
    }

    private static async Task GuessWrong(StaffDevice device, string phone, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await device.SignIn(phone, "0000");
        }
    }
}
