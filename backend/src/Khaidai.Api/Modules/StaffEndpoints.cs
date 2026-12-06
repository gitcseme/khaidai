using System.Security.Claims;
using Khaidai.Core.Sessions;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>Staff sign in with their phone number and 4-digit PIN from any device (ADR 0004).</summary>
public static class StaffEndpoints
{
    public sealed record PhonePinRequest(string Phone, string Pin);

    public sealed record PinRequest(string Pin);

    /// <summary>
    /// Who is signed in, and what their Roles allow: the Staff app shows screens and actions from this alone and
    /// keeps no Role table of its own.
    /// </summary>
    public sealed record StaffMeDto(
        string Name,
        string RestaurantSlug,
        IReadOnlyList<string> Roles,
        IReadOnlyList<string> Permissions,
        IReadOnlyList<string> ManageableRoles);

    public static void MapStaff(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/staff");

        // Signing in finds the Restaurant from the phone number.
        staff.MapPost("/sign-in", SignIn);
        staff.MapPost("/choose-pin", ChoosePin);

        var signedIn = app.MapStaffGroup("/api/staff");

        signedIn.MapPost("/step-up", StepUp);
        signedIn.MapPost("/sign-out", SignOut);
        signedIn.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(Me(user)));
    }

    private static async Task<IResult> SignIn(
        PhonePinRequest request,
        HttpContext http,
        StaffSignIn signIn,
        TimeProvider clock)
    {
        var result = await signIn.SignIn(request.Phone ?? "", request.Pin ?? "");

        return result switch
        {
            SignInResult.SignedIn s => SignedIn(http, s.Session, clock),
            SignInResult.LockedOut locked => Locked(locked),
            _ => Results.Problem("Wrong phone number or PIN.", statusCode: StatusCodes.Status401Unauthorized),
        };
    }

    /// <summary>A new or cleared account is claimed by choosing its PIN, which also signs in.</summary>
    private static async Task<IResult> ChoosePin(
        PhonePinRequest request,
        HttpContext http,
        StaffSignIn signIn,
        TimeProvider clock)
    {
        var result = await signIn.ChoosePin(request.Phone ?? "", request.Pin ?? "");

        return result switch
        {
            SignInResult.SignedIn s => SignedIn(http, s.Session, clock),
            SignInResult.MalformedPin =>
                Results.Problem("A PIN is exactly 4 digits.", statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => Results.Problem(
                "This account can't choose a PIN. Ask your Manager to clear it.",
                statusCode: StatusCodes.Status403Forbidden),
        };
    }

    /// <summary>Entering the PIN again before a sensitive action, on a device that stays signed in.</summary>
    private static async Task<IResult> StepUp(PinRequest request, ClaimsPrincipal user, StaffSignIn signIn)
    {
        var result = await signIn.StepUp(user.StaffSessionId(), request.Pin ?? "");

        return result switch
        {
            SignInResult.SteppedUp => Results.NoContent(),
            SignInResult.LockedOut locked => Locked(locked),
            _ => Results.Problem("Wrong PIN.", statusCode: StatusCodes.Status403Forbidden),
        };
    }

    /// <summary>Ends this device's session only; the Staff member stays signed in elsewhere.</summary>
    private static async Task<IResult> SignOut(ClaimsPrincipal user, HttpContext http, StaffSessions sessions)
    {
        await sessions.End(user.StaffSessionId());
        StaffAuthentication.Cookie.Delete(http);

        return Results.NoContent();
    }

    private static IResult SignedIn(HttpContext http, SessionStarted session, TimeProvider clock)
    {
        StaffAuthentication.Cookie.Set(http, session, clock);

        return Results.Ok();
    }

    private static IResult Locked(SignInResult.LockedOut locked) => locked.Until is { } until
        ? Results.Problem(
            "Too many wrong PINs. Try again in a few minutes.",
            statusCode: StatusCodes.Status423Locked,
            extensions: new Dictionary<string, object?> { ["lockedUntil"] = until })
        : Results.Problem(
            "Too many wrong PINs. Ask your Manager to clear your PIN.",
            statusCode: StatusCodes.Status423Locked);

    private static StaffMeDto Me(ClaimsPrincipal user)
    {
        var roles = user.HeldStaffRoles();

        return new StaffMeDto(
            user.Identity!.Name!,
            user.StaffRestaurantSlug(),
            StaffRoleNames.Of(roles),
            StaffPermissions.Of(roles).Select(p => p.ToString()).ToList(),
            StaffRoleNames.Of(StaffTeam.ManageableBy(roles)));
    }
}
