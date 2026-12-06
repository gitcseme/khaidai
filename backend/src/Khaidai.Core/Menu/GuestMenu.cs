using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

public sealed record GuestMenuView(Restaurant Restaurant, Table Table, IReadOnlyList<GuestCategory> Categories);

public sealed record GuestCategory(Category Category, IReadOnlyList<MenuItem> Items);

/// <summary>
/// The Menu as Guests see it: Categories in order, each with its Menu Items in order. Hidden Menu Items never
/// reach Guests.
/// </summary>
public sealed class GuestMenu(KhaidaiDb db)
{
    /// <summary>The Menu of the Restaurant whose Table has this key; null if there is no such Table.</summary>
    public async Task<GuestMenuView?> AtTable(string tableKey)
    {
        if (!await db.ScopeToRestaurantOfTable(tableKey))
        {
            return null;
        }

        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == table.RestaurantId);
        var categories = await db.Categories.OrderBy(c => c.Position).ToListAsync();
        var items = await db.MenuItems
            .Where(m => !m.Hidden)
            .OrderBy(m => m.Position)
            .ToListAsync();

        // A Category with nothing Guests can see isn't shown either.
        var menu = categories
            .Select(c => new GuestCategory(c, items.Where(m => m.CategoryId == c.Id).ToList()))
            .Where(c => c.Items.Count > 0)
            .ToList();

        return new GuestMenuView(restaurant, table, menu);
    }
}
