using System.Net;
using Khaidai.Api.Tests.Harness;
using Microsoft.AspNetCore.SignalR;

namespace Khaidai.Api.Tests;

/// <summary>Every Staff action is checked at the API against the spec's Role table.</summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class StaffPermissionTests(KhaidaiApp app)
{
    [Fact]
    public async Task Nobody_reaches_the_Kitchen_screen_without_signing_in()
    {
        var device = app.NewStaffDevice();

        Assert.Equal(HttpStatusCode.Unauthorized, (await device.KitchenRoundsResponse()).StatusCode);
        await Assert.ThrowsAsync<HubException>(() => app.OpenKitchenScreen(device));
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Kitchen_Managers_and_Owners_see_the_Kitchen_screen(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var device = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.OK, (await device.KitchenRoundsResponse()).StatusCode);
        await using var _ = await app.OpenKitchenScreen(device);
    }

    [Theory]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Waiters_and_Cashiers_are_kept_off_the_Kitchen_screen(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var device = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await device.KitchenRoundsResponse()).StatusCode);
        await Assert.ThrowsAsync<HubException>(() => app.OpenKitchenScreen(device));
    }

    [Fact]
    public async Task A_Staff_member_with_several_Roles_can_do_what_any_of_them_allows()
    {
        var star = await app.Arrange.Restaurant();
        var device = await app.SignedInStaff(star, StaffRole.Waiter, StaffRole.Kitchen);

        Assert.Equal(HttpStatusCode.OK, (await device.KitchenRoundsResponse()).StatusCode);
    }

    [Theory]
    [InlineData(
        StaffRole.Kitchen,
        new[] { "Kitchen", "VoidItems", "TableCodesAndMessages" },
        new string[0])]
    [InlineData(
        StaffRole.Manager,
        new[]
        {
            "Kitchen", "VoidItems", "TableCodesAndMessages", "WaiterCalls", "SubmitRoundsForGuests",
            "PaymentsAndPhones", "RunTheRestaurant", "ManageStaff", "OrdersList", "ChangeRoundsLater",
        },
        new[] { "Kitchen", "Waiter", "Cashier" })]
    [InlineData(
        StaffRole.Owner,
        new[]
        {
            "Kitchen", "VoidItems", "TableCodesAndMessages", "WaiterCalls", "SubmitRoundsForGuests",
            "PaymentsAndPhones", "RunTheRestaurant", "ManageStaff", "ManageManagersAndOwners", "OrdersList",
            "ChangeRoundsLater",
        },
        new[] { "Kitchen", "Waiter", "Cashier", "Manager", "Owner" })]
    public async Task Me_tells_the_Staff_app_what_each_Role_may_do_and_whom_it_manages(
        StaffRole role,
        string[] permissions,
        string[] manageableRoles)
    {
        var star = await app.Arrange.Restaurant();
        var device = await app.SignedInStaff(star, role);

        var me = await device.Me();

        Assert.Equal([role.ToString()], me.Roles);
        Assert.Equal(permissions, me.Permissions);
        Assert.Equal(manageableRoles, me.ManageableRoles);
    }
}
