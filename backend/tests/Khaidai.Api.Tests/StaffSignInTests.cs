using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class StaffSignInTests(KhaidaiApp app)
{
    [Fact]
    public async Task Staff_sign_in_with_their_phone_number_and_PIN_from_any_device()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.Staff(star, "Rina", pin: "4821", StaffRole.Kitchen, StaffRole.Waiter);
        var device = app.NewStaffDevice();

        var response = await device.SignIn(rina.Phone, "4821");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await device.Me();
        Assert.Equal("Rina", me.Name);
        Assert.Equal(star.Slug, me.RestaurantSlug);
        Assert.Equal(["Kitchen", "Waiter"], me.Roles);
    }

    [Theory]
    [InlineData("+880 {0}-{1}")]
    [InlineData("880{0}{1}")]
    [InlineData("0{0} {1}")]
    public async Task A_phone_number_can_be_typed_with_the_country_code_spaces_or_dashes(string format)
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.Staff(star, "Rina", pin: "4821", StaffRole.Kitchen);
        var typed = string.Format(format, rina.Phone[1..5], rina.Phone[5..]); // 01712345678 → +880 1712-345678

        var response = await app.NewStaffDevice().SignIn(typed, "4821");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task New_Staff_choose_their_own_PIN_within_24_hours_and_are_signed_in()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.NewStaff(star, "Rina", StaffRole.Kitchen);
        var device = app.NewStaffDevice();

        app.Clock.Advance(TimeSpan.FromHours(23));
        var response = await device.ChoosePin(rina.Phone, "4821");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Rina", (await device.Me()).Name);
        Assert.Equal(HttpStatusCode.OK, (await app.NewStaffDevice().SignIn(rina.Phone, "4821")).StatusCode);
    }

    [Fact]
    public async Task A_PIN_once_chosen_cant_be_chosen_again()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.NewStaff(star, "Rina", StaffRole.Kitchen);
        await app.NewStaffDevice().ChoosePin(rina.Phone, "4821");

        var stranger = app.NewStaffDevice();
        var response = await stranger.ChoosePin(rina.Phone, "0000");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.SignIn(rina.Phone, "0000")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await stranger.SignIn(rina.Phone, "4821")).StatusCode);
    }

    [Fact]
    public async Task An_account_not_claimed_within_24_hours_cant_choose_a_PIN_any_more()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.NewStaff(star, "Rina", StaffRole.Kitchen);

        app.Clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));
        var response = await app.NewStaffDevice().ChoosePin(rina.Phone, "4821");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("482")]
    [InlineData("48211")]
    [InlineData("48a1")]
    [InlineData("")]
    public async Task A_PIN_is_exactly_4_digits(string pin)
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.NewStaff(star, "Rina", StaffRole.Kitchen);

        var response = await app.NewStaffDevice().ChoosePin(rina.Phone, pin);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Nobody_signs_in_to_an_account_whose_PIN_isnt_chosen_yet()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.NewStaff(star, "Rina", StaffRole.Kitchen);

        var response = await app.NewStaffDevice().SignIn(rina.Phone, "0000");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_session_lives_on_the_server_and_the_device_keeps_only_an_httpOnly_cookie()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.Staff(star, "Rina", pin: "4821", StaffRole.Kitchen);

        var response = await app.NewStaffDevice().SignIn(rina.Phone, "4821");

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("kd_staff="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("4821", cookie);
    }

    [Fact]
    public async Task A_shared_device_in_daily_use_stays_signed_in()
    {
        var star = await app.Arrange.Restaurant();
        var kitchenTablet = await app.SignedInStaff(star, StaffRole.Kitchen);

        for (var week = 1; week <= 8; week++)
        {
            app.Clock.Advance(TimeSpan.FromDays(7));
            Assert.Equal(HttpStatusCode.OK, (await kitchenTablet.MeResponse()).StatusCode);
        }
    }

    [Fact]
    public async Task A_device_left_unused_for_30_days_is_signed_out()
    {
        var star = await app.Arrange.Restaurant();
        var tablet = await app.SignedInStaff(star, StaffRole.Kitchen);

        app.Clock.Advance(TimeSpan.FromDays(10));
        Assert.Equal(HttpStatusCode.OK, (await tablet.MeResponse()).StatusCode);

        app.Clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(HttpStatusCode.Unauthorized, (await tablet.MeResponse()).StatusCode);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_on_that_device_only()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.Staff(star, "Rina", pin: "4821", StaffRole.Kitchen);
        var tablet = app.NewStaffDevice();
        var phone = app.NewStaffDevice();
        await tablet.SignIn(rina.Phone, "4821");
        await phone.SignIn(rina.Phone, "4821");

        Assert.Equal(HttpStatusCode.NoContent, (await tablet.SignOut()).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await tablet.MeResponse()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await phone.MeResponse()).StatusCode);
    }

    [Fact]
    public async Task A_wrong_PIN_or_an_unknown_phone_number_signs_nobody_in()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Arrange.Staff(star, "Rina", pin: "4821", StaffRole.Kitchen);
        var device = app.NewStaffDevice();

        Assert.Equal(HttpStatusCode.Unauthorized, (await device.SignIn(rina.Phone, "1111")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.SignIn("01999999999", "4821")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.MeResponse()).StatusCode);
    }
}
