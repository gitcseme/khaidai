using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>The Menu as Guests at a Table see it, in both languages; the Guest app picks which to show.</summary>
public static class MenuEndpoints
{
    /// <param name="DefaultLanguage">"en" or "bn": the language the Restaurant shows Guests first.</param>
    public sealed record MenuDto(
        Bilingual Restaurant,
        string Table,
        string DefaultLanguage,
        IReadOnlyList<MenuCategoryDto> Categories);

    public sealed record MenuCategoryDto(Guid Id, Bilingual Name, IReadOnlyList<MenuItemDto> Items);

    public sealed record MenuItemDto(
        Guid Id,
        Bilingual Name,
        Bilingual ShortDescription,
        Bilingual LongDescription,
        Bilingual Ingredients,
        long PricePoisha,
        int? ServesMin,
        int? ServesMax);

    public static void MapMenu(this IEndpointRouteBuilder app)
    {
        app.MapTableGroup().MapGet("/menu", async (string tableKey, GuestMenu guestMenu) =>
            ToDto(await guestMenu.AtTable(tableKey)));
    }

    private static MenuDto ToDto(GuestMenuView menu) => new(
        new Bilingual(menu.Restaurant.NameEn, menu.Restaurant.NameBn),
        menu.Table.Label,
        menu.Restaurant.DefaultLanguage.Code(),
        menu.Categories
            .Select(c => new MenuCategoryDto(c.Category.Id, c.Category.Name, c.Items.Select(ToDto).ToList()))
            .ToList());

    private static MenuItemDto ToDto(MenuItem m) => new(
        m.Id,
        m.Name,
        m.ShortDescription,
        m.LongDescription,
        m.Ingredients,
        m.PricePoisha,
        m.ServesMin,
        m.ServesMax);
}
