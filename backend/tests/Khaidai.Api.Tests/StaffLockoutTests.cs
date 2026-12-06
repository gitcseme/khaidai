using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A 4-digit PIN falls to unattended guessing unless lockouts escalate (ADR 0004): 5 wrong PINs lock
/// the account for 5 minutes, and 3 lockouts in a row lock it until its PIN is cleared.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class StaffLockoutTests(KhaidaiApp app)
{
    private const string RightPin = "4821";
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Five_wrong_PINs_lock_the_account_for_5_minutes()
    {
        var rina = await Rina();
        var device = app.NewStaffDevice();

        await GuessWrong(device, rina, times: 4);

        Assert.Equal(HttpStatusCode.Locked, (await device.SignIn(rina.Phone, "0000")).StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await device.SignIn(rina.Phone, RightPin)).StatusCode);

        app.Clock.Advance(LockTime - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Locked, (await device.SignIn(rina.Phone, RightPin)).StatusCode);

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
    }

    [Fact]
    public async Task Four_wrong_PINs_lock_nothing_and_signing_in_starts_the_count_again()
    {
        var rina = await Rina();
        var device = app.NewStaffDevice();

        await GuessWrong(device, rina, times: 4);
        Assert.Equal(HttpStatusCode.OK, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
        await GuessWrong(device, rina, times: 4);

        Assert.Equal(HttpStatusCode.OK, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
    }

    [Fact]
    public async Task Three_lockouts_in_a_row_lock_the_account_until_its_PIN_is_cleared()
    {
        var rina = await Rina();
        var device = app.NewStaffDevice();

        for (var lockout = 1; lockout <= 3; lockout++)
        {
            await GuessWrong(device, rina, times: 5);
            app.Clock.Advance(LockTime);
        }

        app.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(HttpStatusCode.Locked, (await device.SignIn(rina.Phone, RightPin)).StatusCode);

        await app.Arrange.ClearPin(rina);
        Assert.Equal(HttpStatusCode.OK, (await device.ChoosePin(rina.Phone, "7391")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.NewStaffDevice().SignIn(rina.Phone, "7391")).StatusCode);
    }

    [Fact]
    public async Task Signing_in_between_lockouts_means_they_are_not_in_a_row()
    {
        var rina = await Rina();
        var device = app.NewStaffDevice();

        for (var lockout = 1; lockout <= 2; lockout++)
        {
            await GuessWrong(device, rina, times: 5);
            app.Clock.Advance(LockTime);
        }

        Assert.Equal(HttpStatusCode.OK, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
        await GuessWrong(device, rina, times: 5);
        app.Clock.Advance(LockTime);

        Assert.Equal(HttpStatusCode.OK, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
    }

    [Fact]
    public async Task Guesses_sent_all_at_once_are_still_counted()
    {
        var rina = await Rina();
        var device = app.NewStaffDevice();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => device.SignIn(rina.Phone, $"{i:D4}")));

        Assert.Equal(HttpStatusCode.Locked, (await device.SignIn(rina.Phone, RightPin)).StatusCode);
    }

    private async Task<SeededStaff> Rina()
    {
        var star = await app.Arrange.Restaurant();

        return await app.Arrange.Staff(star, "Rina", RightPin, StaffRole.Kitchen);
    }

    private static async Task GuessWrong(StaffDevice device, SeededStaff staff, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await device.SignIn(staff.Phone, "0000");
        }
    }
}
