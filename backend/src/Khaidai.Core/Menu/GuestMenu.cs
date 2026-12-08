using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

public sealed record GuestMenuView(Restaurant Restaurant, Table Table, IReadOnlyList<GuestSection> Categories);

/// <summary>
/// The Menu as Guests at a Table see it: the Orderable Menu, with the Restaurant and the Table it is read at.
/// </summary>
public sealed class GuestMenu(KhaidaiDb db, OrderableMenu orderable)
{
    /// <summary>The Menu at the Table with this key; the unit of work is scoped to its Restaurant already.</summary>
    public async Task<GuestMenuView> AtTable(string tableKey)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == table.RestaurantId);

        return new GuestMenuView(restaurant, table, await orderable.Sections());
    }
}
