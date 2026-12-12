using Khaidai.Core.Media;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Restaurant finder: Guests find a Restaurant by its name and Area before their visit, from the Guest app's
/// home page.
/// </summary>
public static class FinderEndpoints
{
    /// <param name="Slug">Opens its public page, khaidai.app/r/&lt;slug&gt;.</param>
    /// <param name="Area">The Area it is in; null until its Manager picks one.</param>
    /// <param name="LogoUrl">Its logo, 192 × 192; null for none.</param>
    /// <param name="TopPopularMenuItem">Its most ordered Popular Menu Item, to help Guests choose; null while none is.</param>
    public sealed record FinderResultDto(
        string Slug,
        Bilingual Name,
        RestaurantEndpoints.AreaDto? Area,
        string? LogoUrl,
        Bilingual? TopPopularMenuItem);

    public sealed record FinderListingRequest(bool Listed);

    /// <param name="Listed">Guests find the Restaurant in the finder while it is live and online.</param>
    public sealed record FinderListingDto(bool Listed);

    public static void MapFinder(this IEndpointRouteBuilder app)
    {
        // For anyone, across every Restaurant: Restaurants aren't Restaurant-owned rows, so nothing is scoped.
        app.MapGet("/api/finder", async (string? q, Guid? areaId, RestaurantFinder finder, IMediaUrls urls) =>
            (await finder.Search(q, areaId)).Select(found => ToDto(found, urls)));

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        app.MapStaffGroup("/api/staff/finder-listing")
            .MapPut("", async (FinderListingRequest request, RestaurantOpening opening) =>
                new FinderListingDto(await opening.SetListedInFinder(request.Listed)))
            .RequirePermission(StaffPermission.RunTheRestaurant);
    }

    private static FinderResultDto ToDto(FoundRestaurant found, IMediaUrls urls) => new(
        found.Restaurant.Slug,
        new Bilingual(found.Restaurant.NameEn, found.Restaurant.NameBn),
        found.Area is { } area ? RestaurantEndpoints.ToDto(area) : null,
        RestaurantEndpoints.UrlOf(found.Restaurant, ProfilePhoto.Logo, ProfilePhoto.LogoSize, urls),
        found.TopPopularMenuItem);
}
