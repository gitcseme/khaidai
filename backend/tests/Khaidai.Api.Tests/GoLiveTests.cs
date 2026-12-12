using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Restaurant opens itself to Guests when an Owner or Manager flips Go live. Before it, and while Khaidai Admin has
/// taken it offline, its QR codes say "Opening soon".
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class GoLiveTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_new_Restaurants_QR_codes_say_Opening_soon_until_it_goes_live()
    {
        var moon = await app.RestaurantFromBackOffice();
        var guest = app.NewGuestPhone();

        var before = await guest.OpenTable(moon.TableKey);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, before.StatusCode);
        Assert.Equal("Opening soon.", await before.ProblemDetail());

        (await (await app.SignedInStaff(moon, StaffRole.Owner)).GoLive()).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await guest.OpenTable(moon.TableKey)).StatusCode);
    }

    [Fact]
    public async Task Before_Go_live_a_Guest_cant_join_a_Table_either()
    {
        var moon = await app.RestaurantFromBackOffice();
        var code = Assert.Single(await (await app.SignedInStaff(moon, StaffRole.Owner)).Tables()).Code;

        var joined = await app.NewGuestPhone().EnterTableCode(moon.TableKey, code, "Asha");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, joined.StatusCode);
    }

    [Fact]
    public async Task A_Manager_can_flip_Go_live_back_off()
    {
        var star = await app.Arrange.Restaurant();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        (await manager.GoLive(false)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.NewGuestPhone().OpenTable(star.TableKey)).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Only_Owners_and_Managers_flip_Go_live(StaffRole role)
    {
        var moon = await app.RestaurantFromBackOffice();
        var staff = await app.SignedInStaff(moon, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GoLive()).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.NewGuestPhone().OpenTable(moon.TableKey)).StatusCode);
    }

    [Fact]
    public async Task While_Khaidai_Admin_has_taken_a_Restaurant_offline_its_QR_codes_say_Opening_soon()
    {
        var star = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();
        var guest = app.NewGuestPhone();

        (await admin.TakeOffline(star.Slug)).EnsureSuccessStatusCode();
        var offline = await guest.OpenTable(star.TableKey);
        (await admin.TakeOffline(star.Slug, offline: false)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, offline.StatusCode);
        Assert.Equal("Opening soon.", await offline.ProblemDetail());
        Assert.Equal(HttpStatusCode.OK, (await guest.OpenTable(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task Going_live_doesnt_bring_back_a_Restaurant_Khaidai_Admin_took_offline()
    {
        var star = await app.Arrange.Restaurant();
        (await (await app.SignedInAdmin()).TakeOffline(star.Slug)).EnsureSuccessStatusCode();

        (await (await app.SignedInStaff(star, StaffRole.Owner)).GoLive()).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.NewGuestPhone().OpenTable(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task Only_Khaidai_Admin_takes_a_Restaurant_offline()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.Http.PutAsJsonAsync(
            $"{AdminDevice.RestaurantsPath}/{star.Slug}/offline",
            new OfflineRequest(true));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.NewGuestPhone().OpenTable(star.TableKey)).StatusCode);
    }
}
