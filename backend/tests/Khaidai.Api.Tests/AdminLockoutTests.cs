using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class AdminLockoutTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_wrong_password_or_a_wrong_code_signs_nobody_in()
    {
        var nadia = await app.NewAdmin();
        var device = app.NewAdminDevice();

        var wrongPassword = await device.SignIn(nadia.Email, "not nadia's password", nadia.Authenticator.Code());
        var wrongCode = await device.SignIn(nadia.Email, nadia.Password, WrongCode(nadia));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongCode.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.MeResponse()).StatusCode);
    }

    [Fact]
    public async Task A_code_from_the_authenticator_signs_in_once_only()
    {
        var nadia = await app.NewAdmin();
        var code = nadia.Authenticator.Code();

        var first = await app.NewAdminDevice().SignIn(nadia.Email, nadia.Password, code);
        var replayed = await app.NewAdminDevice().SignIn(nadia.Email, nadia.Password, code);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
    }

    [Fact]
    public async Task A_phone_clock_half_a_minute_off_still_works_but_an_old_code_doesnt()
    {
        var nadia = await app.NewAdmin();
        app.Clock.Advance(TimeSpan.FromSeconds(30)); // half a minute ago, nadia's last code wasn't used yet

        var oldCode = await app.NewAdminDevice()
            .SignIn(nadia.Email, nadia.Password, nadia.Authenticator.CodeFrom(TimeSpan.FromMinutes(2)));
        var slightlyOff = await app.NewAdminDevice()
            .SignIn(nadia.Email, nadia.Password, nadia.Authenticator.CodeFrom(TimeSpan.FromSeconds(30)));

        Assert.Equal(HttpStatusCode.Unauthorized, oldCode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, slightlyOff.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_attempts_lock_the_Admin_account_for_15_minutes()
    {
        var nadia = await app.NewAdmin();
        var device = app.NewAdminDevice();

        await GuessWrong(device, nadia, times: 4);
        var fifth = await device.SignIn(nadia.Email, "still not it", nadia.Authenticator.Code());
        var rightButLocked = await device.SignIn(nadia.Email, nadia.Password, nadia.Authenticator.Code());

        Assert.Equal(HttpStatusCode.Locked, fifth.StatusCode);
        Assert.Equal(HttpStatusCode.Locked, rightButLocked.StatusCode);
        var problem = await fifth.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        Assert.Contains("lockedUntil", problem!.Keys);

        app.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(
            HttpStatusCode.OK,
            (await device.SignIn(nadia.Email, nadia.Password, nadia.Authenticator.Code())).StatusCode);
    }

    [Fact]
    public async Task Signing_in_starts_the_count_of_wrong_attempts_again()
    {
        var nadia = await app.NewAdmin();
        var device = app.NewAdminDevice();

        await GuessWrong(device, nadia, times: 4);
        (await device.SignIn(nadia.Email, nadia.Password, nadia.Authenticator.Code())).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromSeconds(30));
        await GuessWrong(device, nadia, times: 4);

        Assert.Equal(
            HttpStatusCode.OK,
            (await device.SignIn(nadia.Email, nadia.Password, nadia.Authenticator.Code())).StatusCode);
    }

    private static async Task GuessWrong(AdminDevice device, SeededAdmin admin, int times)
    {
        for (var i = 0; i < times; i++)
        {
            var response = await device.SignIn(admin.Email, $"wrong password {i}", admin.Authenticator.Code());
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private static string WrongCode(SeededAdmin admin) =>
        admin.Authenticator.Code() == "000000" ? "111111" : "000000";
}
