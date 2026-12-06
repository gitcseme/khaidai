using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A shared device stays signed in, so sensitive actions (Void, Discount, Clear Table, reopening a Bill,
/// removing a phone) ask for the PIN again. Those actions arrive in later tickets; until then the
/// harness's stand-in sensitive action carries the same requirement.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class StaffStepUpTests(KhaidaiApp app)
{
    private const string RightPin = "4821";

    [Fact]
    public async Task A_sensitive_action_needs_the_PIN_again_even_when_signed_in()
    {
        var (_, device) = await RinaSignedIn();

        Assert.Equal(HttpStatusCode.Forbidden, (await device.SensitiveAction()).StatusCode);
    }

    [Fact]
    public async Task Entering_the_PIN_again_allows_sensitive_actions_for_about_2_minutes()
    {
        var (_, device) = await RinaSignedIn();

        Assert.Equal(HttpStatusCode.NoContent, (await device.StepUp(RightPin)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await device.SensitiveAction()).StatusCode);

        app.Clock.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.NoContent, (await device.SensitiveAction()).StatusCode);

        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await device.SensitiveAction()).StatusCode);
    }

    [Fact]
    public async Task A_step_up_counts_on_the_device_it_was_made_on_only()
    {
        var (rina, tablet) = await RinaSignedIn();
        var phone = app.NewStaffDevice();
        await phone.SignIn(rina.Phone, RightPin);

        await tablet.StepUp(RightPin);

        Assert.Equal(HttpStatusCode.Forbidden, (await phone.SensitiveAction()).StatusCode);
    }

    [Fact]
    public async Task A_wrong_PIN_allows_nothing_and_counts_toward_a_lockout()
    {
        var (rina, device) = await RinaSignedIn();

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await device.StepUp("0000")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Locked, (await device.StepUp("0000")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await device.SensitiveAction()).StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await device.StepUp(RightPin)).StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await app.NewStaffDevice().SignIn(rina.Phone, RightPin)).StatusCode);
    }

    [Fact]
    public async Task A_step_up_locked_out_by_wrong_PINs_says_until_when()
    {
        var (_, device) = await RinaSignedIn();
        for (var i = 0; i < 4; i++)
        {
            await device.StepUp("0000");
        }

        var locked = await device.StepUp("0000");

        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
        Assert.Equal(app.Clock.GetUtcNow() + TimeSpan.FromMinutes(5), await locked.LockedUntil());
        Assert.Equal("Too many wrong PINs. Try again in a few minutes.", await locked.ProblemDetail());
    }

    [Fact]
    public async Task Nobody_steps_up_without_signing_in()
    {
        var device = app.NewStaffDevice();

        Assert.Equal(HttpStatusCode.Unauthorized, (await device.StepUp(RightPin)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.SensitiveAction()).StatusCode);
    }

    private async Task<(SeededStaff Rina, StaffDevice Device)> RinaSignedIn()
    {
        var star = await app.Arrange.Restaurant();
        var rina = await app.Staff(star, "Rina", RightPin, StaffRole.Cashier);
        var device = app.NewStaffDevice();
        (await device.SignIn(rina.Phone, RightPin)).EnsureSuccessStatusCode();

        return (rina, device);
    }
}
