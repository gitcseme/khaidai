using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>The words the Staff app and the back office show when signing in is refused.</summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class SignInRefusalTests(KhaidaiApp app)
{
    private const string RightPin = "4821";

    [Theory]
    [InlineData("wrong PIN", 401, "Wrong phone number or PIN.")]
    [InlineData("unknown phone number", 401, "Wrong phone number or PIN.")]
    [InlineData("PIN that isn't 4 digits", 422, "A PIN is exactly 4 digits.")]
    [InlineData("PIN chosen already", 403, "This account can't choose a PIN. Ask your Manager to clear it.")]
    [InlineData("wrong PIN at step-up", 403, "Wrong PIN.")]
    [InlineData("Staff lockout", 423, "Too many wrong PINs. Try again in a few minutes.")]
    [InlineData(
        "Staff lockout until the PIN is cleared",
        423,
        "Too many wrong PINs. Ask your Manager to clear your PIN.")]
    [InlineData("wrong Khaidai Admin password", 401, "Wrong email, password or code.")]
    [InlineData("Khaidai Admin lockout", 423, "Too many wrong attempts. Try again in 15 minutes.")]
    [InlineData(
        "used setup link",
        404,
        "This setup link has been used or has run out. Ask another Khaidai Admin for a new one.")]
    [InlineData("short setup password", 422, "A password has at least 12 characters.")]
    [InlineData(
        "wrong setup code",
        422,
        "That code doesn't match. Check the authenticator app and try the newest code.")]
    public async Task Each_refused_sign_in_says_why(string refusal, int status, string detail)
    {
        var response = await Refused(refusal);

        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        Assert.Equal(detail, await response.ProblemDetail());
    }

    private Task<HttpResponseMessage> Refused(string refusal) => refusal switch
    {
        "wrong PIN" => WithRina((device, rina) => device.SignIn(rina.Phone, "0000")),
        "unknown phone number" => app.NewStaffDevice().SignIn("01999999999", RightPin),
        "PIN that isn't 4 digits" => ChoosingPin("48a1"),
        "PIN chosen already" => WithRina((device, rina) => device.ChoosePin(rina.Phone, "0000")),
        "wrong PIN at step-up" => WithRina(async (device, rina) =>
        {
            (await device.SignIn(rina.Phone, RightPin)).EnsureSuccessStatusCode();

            return await device.StepUp("0000");
        }),
        "Staff lockout" => WithRina(async (device, rina) =>
        {
            await GuessWrong(device, rina, times: 4);

            return await device.SignIn(rina.Phone, "0000");
        }),
        "Staff lockout until the PIN is cleared" => WithRina(async (device, rina) =>
        {
            for (var lockout = 1; lockout <= 3; lockout++)
            {
                await GuessWrong(device, rina, times: 5);
                app.Clock.Advance(TimeSpan.FromMinutes(5));
            }

            return await device.SignIn(rina.Phone, RightPin);
        }),
        "wrong Khaidai Admin password" => WithNewAdmin((device, admin) =>
            device.SignIn(admin.Email, "not their password", admin.Authenticator.Code())),
        "Khaidai Admin lockout" => WithNewAdmin(async (device, admin) =>
        {
            for (var i = 0; i < 4; i++)
            {
                await device.SignIn(admin.Email, $"wrong password {i}", admin.Authenticator.Code());
            }

            return await device.SignIn(admin.Email, "still not it", admin.Authenticator.Code());
        }),
        "used setup link" => WithSetupLink(async (device, token, authenticator) =>
        {
            (await device.FinishSetup(token, "a long enough password", authenticator.Code()))
                .EnsureSuccessStatusCode();
            app.Clock.Advance(TimeSpan.FromSeconds(30));

            return await app.NewAdminDevice().FinishSetup(token, "a long enough password", authenticator.Code());
        }),
        "short setup password" => WithSetupLink((device, token, authenticator) =>
            device.FinishSetup(token, "eleven char", authenticator.Code())),
        "wrong setup code" => WithSetupLink((device, token, authenticator) =>
            device.FinishSetup(token, "a long enough password", WrongCode(authenticator))),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };

    /// <summary>Rina, Kitchen Staff who chose <see cref="RightPin"/>, and a device nobody is signed in on.</summary>
    private async Task<HttpResponseMessage> WithRina(Func<StaffDevice, SeededStaff, Task<HttpResponseMessage>> act)
    {
        var rina = await app.Staff(await app.Arrange.Restaurant(), "Rina", RightPin, StaffRole.Kitchen);

        return await act(app.NewStaffDevice(), rina);
    }

    private async Task<HttpResponseMessage> ChoosingPin(string pin)
    {
        var newcomer = await app.NewStaff(await app.Arrange.Restaurant(), "Rina", StaffRole.Kitchen);

        return await app.NewStaffDevice().ChoosePin(newcomer.Phone, pin);
    }

    private async Task<HttpResponseMessage> WithNewAdmin(
        Func<AdminDevice, SeededAdmin, Task<HttpResponseMessage>> act) =>
        await act(app.NewAdminDevice(), await app.NewAdmin());

    /// <summary>A setup link for a new Khaidai Admin, with their authenticator once they scan its QR code.</summary>
    private async Task<HttpResponseMessage> WithSetupLink(
        Func<AdminDevice, string, Authenticator, Task<HttpResponseMessage>> act)
    {
        var token = await (await app.SignedInAdmin()).AddedAdminSetupToken($"admin-{Guid.NewGuid():N}@khaidai.test");
        var device = app.NewAdminDevice();
        var setup = await (await device.OpenSetup(token)).Content.ReadFromJsonAsync<AdminSetupDto>();

        return await act(device, token, Authenticator.Scan(app, setup!.TotpUri));
    }

    private static string WrongCode(Authenticator authenticator) =>
        authenticator.Code() == "000000" ? "111111" : "000000";

    private static async Task GuessWrong(StaffDevice device, SeededStaff staff, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await device.SignIn(staff.Phone, "0000");
        }
    }
}
