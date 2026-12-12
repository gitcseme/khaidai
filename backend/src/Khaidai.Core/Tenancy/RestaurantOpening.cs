using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <param name="Live">An Owner or Manager has flipped Go live.</param>
/// <param name="Offline">Khaidai Admin has taken the Restaurant offline.</param>
public sealed record OpeningState(bool Live, bool Offline);

/// <summary>
/// Whether a Restaurant is open to Guests: an Owner or Manager flips Go live once its Menu is ready, and Khaidai
/// Admin may take it offline and back. Until it is open, its QR codes and its public link say "Opening soon". The
/// unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class RestaurantOpening(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>What Guests are told at a Table or the public link of a Restaurant that isn't open to them.</summary>
    public static readonly Refusal OpeningSoon = Refusal.NotOpen("Opening soon.");

    /// <summary>Why Guests can't open the Restaurant's Menu now; null while it is open to them.</summary>
    public async Task<Refusal?> WhyClosed() => (await Restaurant()).OpenToGuests ? null : OpeningSoon;

    /// <summary>Goes live, opening the Restaurant to Guests; or, with <paramref name="live"/> false, closes it again.</summary>
    public async Task<OpeningState> SetLive(bool live)
    {
        var restaurant = await Restaurant();
        restaurant.LiveSince = live ? restaurant.LiveSince ?? clock.GetUtcNow() : null;
        await db.SaveChangesAsync();

        return Of(restaurant);
    }

    /// <summary>Khaidai Admin takes the Restaurant offline, or brings it back online.</summary>
    public async Task<OpeningState> SetOffline(bool offline)
    {
        var restaurant = await Restaurant();
        restaurant.OfflineSince = offline ? restaurant.OfflineSince ?? clock.GetUtcNow() : null;
        await db.SaveChangesAsync();

        return Of(restaurant);
    }

    /// <summary>
    /// An Owner or Manager takes the Restaurant out of the finder, or puts it back. Its QR codes and public link
    /// open either way.
    /// </summary>
    public async Task<bool> SetListedInFinder(bool listed)
    {
        var restaurant = await Restaurant();
        restaurant.ListedInFinder = listed;
        await db.SaveChangesAsync();

        return restaurant.ListedInFinder;
    }

    private Task<Restaurant> Restaurant() => db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);

    private static OpeningState Of(Restaurant restaurant) => new(restaurant.Live, restaurant.Offline);
}
