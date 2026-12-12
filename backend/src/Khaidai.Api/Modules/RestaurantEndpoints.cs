using Khaidai.Core.Media;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Restaurant itself: Owners and Managers set its profile and open it to Guests with Go live; anyone reads the
/// Area list it picks its Area from.
/// </summary>
public static class RestaurantEndpoints
{
    public sealed record LiveRequest(bool Live);

    /// <param name="Live">An Owner or Manager has flipped Go live.</param>
    /// <param name="Offline">Khaidai Admin has taken it offline: Guests see "Opening soon" even after Go live.</param>
    public sealed record OpeningDto(bool Live, bool Offline);

    /// <param name="AreaId">From the Area list (<c>GET /api/areas</c>); null for none yet.</param>
    /// <param name="Address">Blank texts are left out, as null.</param>
    public sealed record ProfileRequest(
        string NameEn,
        string NameBn,
        Guid? AreaId,
        string? Address,
        string? Phone,
        string? OpeningHours);

    /// <param name="Slug">In the public link khaidai.app/r/&lt;slug&gt;; only Khaidai Admin changes it.</param>
    /// <param name="PublicUrl">The public link itself, on the Guest app, to share or print on a poster.</param>
    /// <param name="LogoUrl">The logo, 192 × 192; null for none.</param>
    /// <param name="CoverUrl">The cover photo as the public page shows it, 640 × 336; null for none.</param>
    /// <param name="Live">An Owner or Manager has flipped Go live.</param>
    /// <param name="Offline">Khaidai Admin has taken it offline: Guests see "Opening soon" even after Go live.</param>
    /// <param name="ListedInFinder">Guests find it in the finder while it is live and online.</param>
    public sealed record ProfileDto(
        Bilingual Name,
        string Slug,
        string PublicUrl,
        Guid? AreaId,
        string? Address,
        string? Phone,
        string? OpeningHours,
        string? LogoUrl,
        string? CoverUrl,
        bool Live,
        bool Offline,
        bool ListedInFinder);

    /// <summary>One entry of the Area list: Dhaka › Dhanmondi.</summary>
    public sealed record AreaDto(Guid Id, Bilingual City, Bilingual Name);

    public static void MapRestaurant(this IEndpointRouteBuilder app)
    {
        // The Area list is the same for everyone: Restaurants pick from it, Guests filter the finder by it.
        app.MapGet("/api/areas", async (Areas areas) => (await areas.All()).Select(ToDto));

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var staff = app.MapStaffGroup("/api/staff");

        staff.MapPut("/live", async (LiveRequest request, RestaurantOpening opening) =>
                ToDto(await opening.SetLive(request.Live)))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        var profiles = app.MapStaffGroup("/api/staff/profile").RequirePermission(StaffPermission.RunTheRestaurant);

        profiles.MapGet("", async (RestaurantProfile profile, [AsParameters] ProfileAnswer answer) =>
            answer.Of(await profile.Get()));
        profiles.MapPut(
            "",
            async (ProfileRequest request, RestaurantProfile profile, [AsParameters] ProfileAnswer answer) =>
                await profile.Change(Entry(request)).Answer(r => Results.Ok(answer.Of(r))));

        // The photo as the browser cropped and compressed it, as the request's whole body, typed by Content-Type.
        foreach (var (path, photo) in new[] { ("/logo", ProfilePhoto.Logo), ("/cover", ProfilePhoto.Cover) })
        {
            profiles.MapPut(
                path,
                async (HttpRequest request, RestaurantProfile profile, [AsParameters] ProfileAnswer answer) =>
                    await profile.SetPhoto(photo, await request.ReadPhoto(), request.ContentType)
                        .Answer(r => Results.Ok(answer.Of(r))));
            profiles.MapDelete(path, async (RestaurantProfile profile, [AsParameters] ProfileAnswer answer) =>
                answer.Of(await profile.RemovePhoto(photo)));
        }
    }

    /// <summary>What answers with a profile needs: where its photos are served, and where the Guest app is.</summary>
    public sealed record ProfileAnswer(IMediaUrls Urls, IConfiguration Config)
    {
        public ProfileDto Of(Restaurant restaurant) => new(
            new Bilingual(restaurant.NameEn, restaurant.NameBn),
            restaurant.Slug,
            PublicUrl(Config, restaurant),
            restaurant.AreaId,
            restaurant.Address,
            restaurant.Phone,
            restaurant.OpeningHours,
            UrlOf(restaurant, ProfilePhoto.Logo, ProfilePhoto.LogoSize, Urls),
            UrlOf(restaurant, ProfilePhoto.Cover, ProfilePhoto.CoverSize, Urls),
            restaurant.Live,
            restaurant.Offline,
            restaurant.ListedInFinder);
    }

    private static ProfileEntry Entry(ProfileRequest request) => new(
        request.NameEn ?? "",
        request.NameBn ?? "",
        request.AreaId,
        request.Address,
        request.Phone,
        request.OpeningHours);

    /// <summary>The Restaurant's public link: the Guest app's address, then /r/ and its slug.</summary>
    public static string PublicUrl(IConfiguration config, Restaurant restaurant) =>
        $"{TableEndpoints.GuestApp(config)}/r/{restaurant.Slug}";

    /// <summary>Where phones download one size of the Restaurant's logo or cover; null when it has none.</summary>
    public static string? UrlOf(Restaurant restaurant, ProfilePhoto photo, ProfilePhotoSize size, IMediaUrls urls) =>
        photo.KeyOf(restaurant, size) is { } key ? urls.UrlOf(key) : null;

    public static OpeningDto ToDto(OpeningState state) => new(state.Live, state.Offline);

    public static AreaDto ToDto(Area area) =>
        new(area.Id, new Bilingual(area.CityEn, area.CityBn), new Bilingual(area.NameEn, area.NameBn));
}
