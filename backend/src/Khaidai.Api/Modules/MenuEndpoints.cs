using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Modules;

public static class MenuEndpoints
{
    public sealed record MenuDto(string Restaurant, string Table, IReadOnlyList<MenuItemDto> Items);

    public sealed record MenuItemDto(Guid Id, string NameEn, string? NameBn, long PricePoisha);

    public static void MapMenu(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tables/{tableKey}/menu", async (string tableKey, KhaidaiDb db) =>
        {
            if (!await db.ScopeToRestaurantOfTable(tableKey))
            {
                return Results.NotFound();
            }

            var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
            var restaurant = await db.Restaurants.SingleAsync(r => r.Id == table.RestaurantId);

            var items = await db.MenuItems
                .OrderBy(m => m.Position)
                .Select(m => new MenuItemDto(m.Id, m.NameEn, m.NameBn, m.PricePoisha))
                .ToListAsync();

            return Results.Ok(new MenuDto(restaurant.NameEn, table.Label, items));
        });
    }
}
