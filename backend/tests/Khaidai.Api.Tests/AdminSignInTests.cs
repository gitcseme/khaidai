using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class AdminSignInTests(KhaidaiApp app)
{
    [Fact]
    public async Task Khaidai_Admin_signs_in_with_email_password_and_a_code_from_their_authenticator_app()
    {
        app.Clock.Advance(TimeSpan.FromSeconds(30));
        var device = app.NewAdminDevice();

        var response = await device
            .SignIn(KhaidaiApp.AdminEmail, KhaidaiApp.AdminPassword, app.AdminAuthenticator.Code());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(KhaidaiApp.AdminEmail, (await device.Me()).Email);
    }

    [Fact]
    public async Task An_Admin_stays_signed_in_for_12_hours_from_signing_in_however_busy()
    {
        var device = await app.SignedInAdmin();

        for (var hour = 1; hour < 12; hour++)
        {
            app.Clock.Advance(TimeSpan.FromHours(1));
            Assert.Equal(HttpStatusCode.OK, (await device.MeResponse()).StatusCode);
        }

        app.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.MeResponse()).StatusCode);
    }

    [Fact]
    public async Task Signing_out_ends_the_Admin_session_on_that_device()
    {
        var device = await app.SignedInAdmin();

        Assert.Equal(HttpStatusCode.NoContent, (await device.SignOut()).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await device.MeResponse()).StatusCode);
    }

    [Fact]
    public async Task Staff_even_Owners_cant_reach_the_back_office()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.Http.GetAsync(AdminDevice.MePath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_email_signs_nobody_in()
    {
        app.Clock.Advance(TimeSpan.FromSeconds(30));

        var response = await app.NewAdminDevice()
            .SignIn("nobody@khaidai.test", KhaidaiApp.AdminPassword, app.AdminAuthenticator.Code());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
