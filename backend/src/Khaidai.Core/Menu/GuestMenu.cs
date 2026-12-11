using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

public sealed record GuestMenuView(Restaurant Restaurant, Table Table, IReadOnlyList<GuestSection> Categories);

/// <param name="Area">The Area the Restaurant is in; null until its Manager picks one.</param>
public sealed record PublicMenuView(Restaurant Restaurant, Area? Area, IReadOnlyList<GuestSection> Categories);

/// <summary>
/// The Menu as Guests see it: the Orderable Menu, with the Restaurant and the Table it is read at, or from a
/// distance, with what its public page says about the Restaurant. The unit of work is scoped to the Restaurant
/// already.
/// </summary>
public sealed class GuestMenu(KhaidaiDb db, OrderableMenu orderable)
{
    /// <summary>The Menu at the Table with this key.</summary>
    public async Task<GuestMenuView> AtTable(string tableKey)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == table.RestaurantId);

        return new GuestMenuView(restaurant, table, await orderable.Sections());
    }

    /// <summary>The same Menu from a distance, on the Restaurant's public page.</summary>
    public async Task<PublicMenuView> FromADistance()
    {
        var restaurantId = db.RestaurantId;
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == restaurantId);
        var area = restaurant.AreaId is { } areaId ? await db.Areas.SingleAsync(a => a.Id == areaId) : null;

        return new PublicMenuView(restaurant, area, await orderable.Sections());
    }
}
