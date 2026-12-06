using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class AdminAccountsTests(KhaidaiApp app)
{
    [Fact]
    public async Task An_Admin_adds_another_who_sets_their_own_password_and_authenticator_from_a_setup_link()
    {
        var setupToken = await (await app.SignedInAdmin()).AddedAdminSetupToken("Nadia@Khaidai.test");
        var nadiasLaptop = app.NewAdminDevice();

        var setup = await (await nadiasLaptop.OpenSetup(setupToken)).Content.ReadFromJsonAsync<AdminSetupDto>();
        var nadiasPhone = Authenticator.Scan(app, setup!.TotpUri);
        var finished = await nadiasLaptop.FinishSetup(setupToken, "nadia's long password", nadiasPhone.Code());

        Assert.Equal("nadia@khaidai.test", setup.Email);
        Assert.Equal(HttpStatusCode.OK, finished.StatusCode);
        Assert.Equal("nadia@khaidai.test", (await nadiasLaptop.Me()).Email);

        app.Clock.Advance(TimeSpan.FromSeconds(30));
        var later = await app.NewAdminDevice()
            .SignIn("nadia@khaidai.test", "nadia's long password", nadiasPhone.Code());
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }

    [Fact]
    public async Task A_setup_link_works_once()
    {
        var setupToken = await (await app.SignedInAdmin()).AddedAdminSetupToken(NewEmail());
        var device = app.NewAdminDevice();
        var setup = await (await device.OpenSetup(setupToken)).Content.ReadFromJsonAsync<AdminSetupDto>();
        var authenticator = Authenticator.Scan(app, setup!.TotpUri);
        await device.FinishSetup(setupToken, "a long enough password", authenticator.Code());

        var stranger = app.NewAdminDevice();
        app.Clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.OpenSetup(setupToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await stranger.FinishSetup(setupToken, "the stranger's password", authenticator.Code())).StatusCode);
    }

    [Fact]
    public async Task A_setup_link_runs_out_after_24_hours()
    {
        var setupToken = await (await app.SignedInAdmin()).AddedAdminSetupToken(NewEmail());

        app.Clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.NotFound, (await app.NewAdminDevice().OpenSetup(setupToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_needs_a_password_of_at_least_12_characters_and_a_right_code()
    {
        var setupToken = await (await app.SignedInAdmin()).AddedAdminSetupToken(NewEmail());
        var device = app.NewAdminDevice();
        var setup = await (await device.OpenSetup(setupToken)).Content.ReadFromJsonAsync<AdminSetupDto>();
        var authenticator = Authenticator.Scan(app, setup!.TotpUri);

        var shortPassword = await device.FinishSetup(setupToken, "eleven char", authenticator.Code());
        var wrongCode = await device.FinishSetup(setupToken, "a long enough password", WrongCode(authenticator));
        var right = await device.FinishSetup(setupToken, "a long enough password", authenticator.Code());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortPassword.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongCode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
    }

    [Fact]
    public async Task An_email_belongs_to_one_Admin_only()
    {
        var admin = await app.SignedInAdmin();

        var response = await admin.AddAdmin(KhaidaiApp.AdminEmail.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Only_a_signed_in_Admin_adds_Admins()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var asOwner = await owner.Http.PostAsJsonAsync("/api/admin/admins", new AddAdminRequest(NewEmail()));
        var asNobody = await app.NewAdminDevice().AddAdmin(NewEmail());

        Assert.Equal(HttpStatusCode.Unauthorized, asOwner.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asNobody.StatusCode);
    }

    private static string NewEmail() => $"admin-{Guid.NewGuid():N}@khaidai.test";

    private static string WrongCode(Authenticator authenticator) =>
        authenticator.Code() == "000000" ? "111111" : "000000";
}
