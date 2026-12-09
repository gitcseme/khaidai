using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Managers and Owners set how their Restaurant's Bills are worked out: the VAT rate (5%, 15% or none), whether Menu
/// prices include VAT, and the service-charge percentage.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class BillSettingsTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_new_Restaurant_charges_no_VAT_and_no_service_charge()
    {
        var star = await app.Arrange.Restaurant();

        Assert.Equal(
            new BillSettingsDto(0, false, 0),
            await (await app.SignedInStaff(star, StaffRole.Manager)).BillSettings());
    }

    [Theory]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Managers_and_Owners_set_the_VAT_rate_prices_including_VAT_and_the_service_charge(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, role);

        var changed = await manager.ChangeBillSettings(
            vatPercent: 15,
            pricesIncludeVat: true,
            serviceChargePercent: 10);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(new BillSettingsDto(15, true, 10), await manager.BillSettings());
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Other_Roles_dont_set_how_Bills_are_worked_out(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.BillSettingsResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.ChangeBillSettings(5, false, 0)).StatusCode);
    }

    [Theory]
    [InlineData(10, 0, "The VAT rate is 5%, 15% or none.")]
    [InlineData(-5, 0, "The VAT rate is 5%, 15% or none.")]
    [InlineData(5, 21, "The service charge is 0% to 20%.")]
    [InlineData(5, -1, "The service charge is 0% to 20%.")]
    public async Task A_VAT_rate_or_service_charge_out_of_bounds_is_refused(int vat, int serviceCharge, string why)
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var refused = await manager.ChangeBillSettings(vat, pricesIncludeVat: false, serviceCharge);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(why, await refused.ProblemDetail());
        Assert.Equal(new BillSettingsDto(0, false, 0), await manager.BillSettings());
    }

    [Fact]
    public async Task The_Restaurants_BIN_for_its_paid_Bills_is_9_or_13_digits()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var refused = await manager.ChangeBillSettings(15, pricesIncludeVat: false, 0, bin: "BIN-12");
        (await manager.ChangeBillSettings(15, pricesIncludeVat: false, 0, bin: " 0001234560101 ")).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("The Restaurant's BIN is 9 or 13 digits.", await refused.ProblemDetail());
        Assert.Equal(new BillSettingsDto(15, false, 0, "0001234560101"), await manager.BillSettings());
    }
}
