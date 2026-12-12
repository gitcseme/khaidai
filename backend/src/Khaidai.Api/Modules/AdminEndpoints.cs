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

    /// <param name="Live">Its Owner or a Manager has flipped Go live.</param>
    /// <param name="Offline">Khaidai Admin has taken it offline.</param>
    public sealed record AdminRestaurantDto(string Slug, Bilingual Name, bool Live, bool Offline);

    public sealed record SlugRequest(string Slug);

    /// <param name="MaxPhotosPerMenuItem">From 0 to 10; lowering it keeps the photos already there.</param>
    /// <param name="VideoAllowed">Whether each Menu Item may have a video; turning it off keeps the videos already there.</param>
    public sealed record MediaLimitsDto(int MaxPhotosPerMenuItem, bool VideoAllowed);

    public sealed record OfflineRequest(bool Offline);

    public sealed record AreaRequest(string CityEn, string CityBn, string NameEn, string NameBn);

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
            .Select(r => new AdminRestaurantDto(
                r.Slug,
                new Bilingual(r.NameEn, r.NameBn),
                r.Live,
                r.Offline)));
        signedIn.MapPost("/restaurants", CreateRestaurant);

        // The Area list Restaurants pick from: Khaidai Admin's alone to change.
        signedIn.MapPost("/areas", async (AreaRequest request, Areas areas) =>
            await areas.Add(Entry(request)).Answer(area => Results.Created(
                $"/api/admin/areas/{area.Id}",
                RestaurantEndpoints.ToDto(area))));
        signedIn.MapPut("/areas/{id:guid}", async (Guid id, AreaRequest request, Areas areas) =>
            await areas.Change(id, Entry(request)).Answer(area => Results.Ok(RestaurantEndpoints.ToDto(area))));
        signedIn.MapDelete("/areas/{id:guid}", async (Guid id, Areas areas) =>
            await areas.Remove(id).Answer(_ => Results.NoContent()));

        // How much media each Restaurant may upload: Khaidai Admin's to set, for the Restaurant in the URL.
        var restaurant = app.MapAdminRestaurantGroup();
        restaurant.MapGet("/media-limits", async (MediaLimits limits) => ToDto(await limits.Get()));
        restaurant.MapPut("/media-limits", async (MediaLimitsDto request, MediaLimits limits) =>
            await limits.Change(new MediaLimitsSettings(request.MaxPhotosPerMenuItem, request.VideoAllowed))
                .Answer(changed => Results.Ok(ToDto(changed))));

        // Taking a Restaurant offline stops Guests opening it, whether or not it has gone live.
        restaurant.MapPut("/offline", async (OfflineRequest request, RestaurantOpening opening) =>
            RestaurantEndpoints.ToDto(await opening.SetOffline(request.Offline)));

        // A new slug breaks the old public link on every poster, so only Khaidai Admin changes it.
        restaurant.MapPut("/slug", async (SlugRequest request, RestaurantOnboarding onboarding) =>
            await onboarding.ChangeSlug(request.Slug ?? "")
                .Answer(changed => Results.Ok(new RestaurantCreatedDto(changed.Slug))));
    }

    private static MediaLimitsDto ToDto(MediaLimitsSettings limits) => new(limits.MaxPhotosPerMenuItem, limits.VideoAllowed);

    private static AreaEntry Entry(AreaRequest request) =>
        new(request.CityEn ?? "", request.CityBn ?? "", request.NameEn ?? "", request.NameBn ?? "");

    private static async Task<IResult> SignIn(
        AdminSignInRequest request,
        HttpContext http,
        AdminSignIn signIn,
        TimeProvider clock) =>
        await signIn.SignIn(request.Email ?? "", request.Password ?? "", request.Code ?? "")
            .Answer(session => AdminAuthentication.Cookie.SignedIn(http, session, clock));

    private static async Task<IResult> SignOut(ClaimsPrincipal user, HttpContext http, AdminSessions sessions)
    {
        await sessions.End(AdminAuthentication.SessionId(user));
        AdminAuthentication.Cookie.Delete(http);

        return Results.NoContent();
    }

    /// <summary>
    /// Adds a Khaidai Admin; the answer carries the setup link's token, to hand to the new Khaidai Admin privately.
    /// </summary>
    private static async Task<IResult> AddAdmin(AddAdminRequest request, AdminAccounts accounts) =>
        await accounts.Add(request.Email ?? "").Answer(setupToken => Results.Ok(new AdminAddedDto(setupToken)));

    private static async Task<IResult> OpenSetup(string setupToken, AdminAccounts accounts) =>
        await accounts.OpenSetup(setupToken).Answer(setup => Results.Ok(new AdminSetupDto(setup.Email, setup.TotpUri)));

    private static async Task<IResult> FinishSetup(
        string setupToken,
        AdminSetupRequest request,
        HttpContext http,
        AdminAccounts accounts,
        TimeProvider clock) =>
        await accounts.FinishSetup(setupToken, request.Password ?? "", request.Code ?? "")
            .Answer(session => AdminAuthentication.Cookie.SignedIn(http, session, clock));

    /// <summary>Creates a Restaurant with its first Owner, who then has 24 hours to choose a PIN.</summary>
    private static async Task<IResult> CreateRestaurant(
        CreateRestaurantRequest request,
        RestaurantOnboarding onboarding)
    {
        var restaurant = new NewRestaurant(
            request.NameEn ?? "",
            request.NameBn ?? "",
            request.Slug ?? "",
            request.Owner?.Name ?? "",
            request.Owner?.Phone ?? "");

        return await onboarding.Create(restaurant).Answer(created => Results.Created(
            $"/api/admin/restaurants/{created.Slug}",
            new RestaurantCreatedDto(created.Slug)));
    }
}
