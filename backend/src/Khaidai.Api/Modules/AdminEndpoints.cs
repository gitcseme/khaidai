using System.Security.Claims;
using Khaidai.Core.Admin;
using Khaidai.Core.Menu;
using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>The back office: Khaidai Admin signs in with email, password and an authenticator code.</summary>
public static class AdminEndpoints
{
    public sealed record AdminSignInRequest(string Email, string Password, string Code);

    public sealed record AdminMeDto(string Email);

    public sealed record AddAdminRequest(string Email);

    public sealed record AdminAddedDto(string SetupToken);

    public sealed record AdminSetupDto(string Email, string TotpUri);

    public sealed record AdminSetupRequest(string Password, string Code);

    public sealed record NewOwnerRequest(string Name, string Phone);

    public sealed record CreateRestaurantRequest(string NameEn, string NameBn, string Slug, NewOwnerRequest Owner);

    public sealed record RestaurantCreatedDto(string Slug);

    public sealed record AdminRestaurantDto(string Slug, Bilingual Name);

    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin");

        admin.MapPost("/sign-in", SignIn);
        admin.MapGet("/setup/{setupToken}", OpenSetup);
        admin.MapPost("/setup/{setupToken}", FinishSetup);

        var signedIn = admin.MapGroup("").RequireAuthorization(AdminAuthentication.Policy);

        signedIn.MapPost("/sign-out", SignOut);
        signedIn.MapGet("/me", (ClaimsPrincipal user) => new AdminMeDto(user.FindFirstValue(ClaimTypes.Email)!));
        signedIn.MapPost("/admins", AddAdmin);
        signedIn.MapGet("/restaurants", async (RestaurantOnboarding onboarding) => (await onboarding.All())
            .Select(r => new AdminRestaurantDto(r.Slug, new Bilingual(r.NameEn, r.NameBn))));
        signedIn.MapPost("/restaurants", CreateRestaurant);
    }

    private static async Task<IResult> SignIn(
        AdminSignInRequest request,
        HttpContext http,
        AdminSignIn signIn,
        TimeProvider clock)
    {
        var result = await signIn.SignIn(request.Email ?? "", request.Password ?? "", request.Code ?? "");

        return result switch
        {
            AdminSignInResult.SignedIn s => SignedIn(http, s.Session, clock),
            AdminSignInResult.LockedOut locked => Results.Problem(
                "Too many wrong attempts. Try again in 15 minutes.",
                statusCode: StatusCodes.Status423Locked,
                extensions: new Dictionary<string, object?> { ["lockedUntil"] = locked.Until }),
            _ => Results.Problem("Wrong email, password or code.", statusCode: StatusCodes.Status401Unauthorized),
        };
    }

    private static async Task<IResult> SignOut(ClaimsPrincipal user, HttpContext http, AdminSessions sessions)
    {
        await sessions.End(AdminAuthentication.SessionId(user));
        AdminAuthentication.Cookie.Delete(http);

        return Results.NoContent();
    }

    /// <summary>
    /// Adds a Khaidai Admin; the answer carries the setup link's token, to hand to the new Khaidai Admin privately.
    /// </summary>
    private static async Task<IResult> AddAdmin(AddAdminRequest request, AdminAccounts accounts)
    {
        var result = await accounts.Add(request.Email ?? "");

        return result switch
        {
            AddAdminResult.Added added => Results.Ok(new AdminAddedDto(added.SetupToken)),
            AddAdminResult.EmailTaken =>
                Results.Problem(
                    "A Khaidai Admin with that email already exists.",
                    statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem("That isn't an email address.", statusCode: StatusCodes.Status422UnprocessableEntity),
        };
    }

    private static async Task<IResult> OpenSetup(string setupToken, AdminAccounts accounts) =>
        await accounts.OpenSetup(setupToken) is { } setup
            ? Results.Ok(new AdminSetupDto(setup.Email, setup.TotpUri))
            : NoSuchLink();

    private static async Task<IResult> FinishSetup(
        string setupToken,
        AdminSetupRequest request,
        HttpContext http,
        AdminAccounts accounts,
        TimeProvider clock)
    {
        var result = await accounts.FinishSetup(setupToken, request.Password ?? "", request.Code ?? "");

        return result switch
        {
            FinishSetupResult.SignedIn s => SignedIn(http, s.Session, clock),
            FinishSetupResult.PasswordTooShort => Results.Problem(
                $"A password has at least {KhaidaiAdmin.MinimumPasswordLength} characters.",
                statusCode: StatusCodes.Status422UnprocessableEntity),
            FinishSetupResult.WrongCode => Results.Problem(
                "That code doesn't match. Check the authenticator app and try the newest code.",
                statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => NoSuchLink(),
        };
    }

    /// <summary>Creates a Restaurant with its first Owner, who then has 24 hours to choose a PIN.</summary>
    private static async Task<IResult> CreateRestaurant(
        CreateRestaurantRequest request,
        RestaurantOnboarding onboarding)
    {
        var result = await onboarding.Create(new NewRestaurant(
            request.NameEn ?? "",
            request.NameBn ?? "",
            request.Slug ?? "",
            request.Owner?.Name ?? "",
            request.Owner?.Phone ?? ""));

        return result switch
        {
            CreateRestaurantResult.Created c => Results.Created(
                $"/api/admin/restaurants/{c.Restaurant.Slug}",
                new RestaurantCreatedDto(c.Restaurant.Slug)),
            CreateRestaurantResult.Invalid invalid =>
                Results.Problem(invalid.Reason, statusCode: StatusCodes.Status422UnprocessableEntity),
            CreateRestaurantResult.SlugTaken =>
                Results.Problem("Another Restaurant has that slug.", statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem(
                "That phone number already signs in a Staff member, here or at another Restaurant.",
                statusCode: StatusCodes.Status409Conflict),
        };
    }

    private static IResult SignedIn(HttpContext http, SessionStarted session, TimeProvider clock)
    {
        AdminAuthentication.Cookie.Set(http, session, clock);

        return Results.Ok();
    }

    private static IResult NoSuchLink() => Results.Problem(
        "This setup link has been used or has run out. Ask another Khaidai Admin for a new one.",
        statusCode: StatusCodes.Status404NotFound);
}
