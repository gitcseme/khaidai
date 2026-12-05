using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Modules;

public static class MenuEndpoints
{
    public sealed record MenuView(string Restaurant, string Table, IReadOnlyList<MenuItemView> Items);

    public sealed record MenuItemView(Guid Id, string NameEn, string? NameBn, long PricePoisha);

    public static void MapMenu(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tables/{tableKey}/menu", async (string tableKey, KhaidaiDb db) =>
        {
            var table = await db.Tables.SingleOrDefaultAsync(t => t.Key == tableKey);
            if (table is null)
            {
                return Results.NotFound();
            }

            var restaurant = await db.Restaurants.SingleAsync(r => r.Id == table.RestaurantId);

            var items = await db.MenuItems
                .Where(m => m.RestaurantId == restaurant.Id)
                .OrderBy(m => m.Position)
                .Select(m => new MenuItemView(m.Id, m.NameEn, m.NameBn, m.PricePoisha))
                .ToListAsync();

            return Results.Ok(new MenuView(restaurant.NameEn, table.Label, items));
        });
    }
}
