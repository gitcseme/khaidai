using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <param name="MaxPhotosPerMenuItem">How many photos each of the Restaurant's Menu Items may have.</param>
public sealed record MediaLimitsSettings(int MaxPhotosPerMenuItem);

/// <summary>
/// How much media Khaidai Admin lets a Restaurant upload, to keep storage under control. Lowering a limit keeps the
/// media already there; it only stops new uploads. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class MediaLimits(KhaidaiDb db)
{
    public const int DefaultMaxPhotosPerMenuItem = 3;
    public const int MostPhotosPerMenuItem = 10;

    public async Task<MediaLimitsSettings> Get() => Of(await Restaurant());

    public async Task<Outcome<MediaLimitsSettings>> Change(MediaLimitsSettings limits)
    {
        if (limits.MaxPhotosPerMenuItem is < 0 or > MostPhotosPerMenuItem)
        {
            return Refusal.Invalid($"A Menu Item may have from 0 to {MostPhotosPerMenuItem} photos.");
        }

        var restaurant = await Restaurant();
        restaurant.MaxPhotosPerMenuItem = limits.MaxPhotosPerMenuItem;
        await db.SaveChangesAsync();

        return Of(restaurant);
    }

    private Task<Restaurant> Restaurant() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);

    private static MediaLimitsSettings Of(Restaurant restaurant) => new(restaurant.MaxPhotosPerMenuItem);
}
