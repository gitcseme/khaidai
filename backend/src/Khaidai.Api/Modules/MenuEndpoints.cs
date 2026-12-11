using Khaidai.Core.Media;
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

    /// <param name="ServingHours">When its Menu Items can be ordered at the Table; null for all day.</param>
    public sealed record MenuCategoryDto(
        Guid Id,
        Bilingual Name,
        ServingHoursDto? ServingHours,
        IReadOnlyList<MenuItemDto> Items,
        string Colour);

    /// <summary>Serving Hours in Bangladesh time, "HH:mm"; <paramref name="Until"/> may be past midnight.</summary>
    public sealed record ServingHoursDto(string From, string Until);

    /// <param name="Tags">From the fixed list: "Vegetarian", "ContainsBeef", "ContainsSeafood", "ContainsNuts".</param>
    /// <param name="SpiceLevel">From 0, not spicy, to 3; null when the Restaurant didn't say.</param>
    /// <param name="SoldOut">Sold Out for the rest of the business day: shown, but it can't be ordered.</param>
    /// <param name="AvailableFrom">Outside its Category's Serving Hours: when they start again, "HH:mm".</param>
    /// <param name="Photos">Those ready to show, in order: the first is its thumbnail on the Menu.</param>
    public sealed record MenuItemDto(
        Guid Id,
        Bilingual Name,
        Bilingual ShortDescription,
        Bilingual LongDescription,
        Bilingual Ingredients,
        long PricePoisha,
        int? ServesMin,
        int? ServesMax,
        IReadOnlyList<OptionGroupDto> OptionGroups,
        IReadOnlyList<string> Tags,
        int? SpiceLevel,
        bool Recommended,
        bool SoldOut,
        string? AvailableFrom,
        IReadOnlyList<MenuPhotoDto> Photos);

    /// <summary>A photo in the sizes Guests see: on the Menu row, and in the detail page's gallery.</summary>
    public sealed record MenuPhotoDto(string ThumbnailUrl, string LargeUrl);

    /// <param name="MaxPicks">Pick-several only: at most this many Options; null for no maximum.</param>
    public sealed record OptionGroupDto(
        Guid Id,
        Bilingual Name,
        bool PickSeveral,
        bool Required,
        int? MaxPicks,
        IReadOnlyList<OptionDto> Options);

    /// <param name="PriceAdditionPoisha">Added to the Menu Item's price when picked.</param>
    /// <param name="ServesMin">With <paramref name="ServesMax"/>, the serves-N picking it gives; null leaves the Menu Item's.</param>
    public sealed record OptionDto(Guid Id, Bilingual Name, long PriceAdditionPoisha, int? ServesMin, int? ServesMax);

    public static void MapMenu(this IEndpointRouteBuilder app)
    {
        app.MapTableGroup().MapGet("/menu", async (string tableKey, GuestMenu guestMenu, IMediaUrls urls) =>
            ToDto(await guestMenu.AtTable(tableKey), urls));
    }

    private static MenuDto ToDto(GuestMenuView menu, IMediaUrls urls) => new(
        new Bilingual(menu.Restaurant.NameEn, menu.Restaurant.NameBn),
        menu.Table.Label,
        menu.Restaurant.DefaultLanguage.Code(),
        menu.Categories
            .Select(c => new MenuCategoryDto(
                c.Category.Id,
                c.Category.Name,
                ToDto(c.Category.ServingHours),
                c.Items.Select(i => ToDto(i, urls)).ToList(),
                c.Category.Colour))
            .ToList());

    private static MenuItemDto ToDto(GuestItem shown, IMediaUrls urls)
    {
        var m = shown.Item;

        return new MenuItemDto(
            m.Id,
            m.Name,
            m.ShortDescription,
            m.LongDescription,
            m.Ingredients,
            m.PricePoisha,
            m.ServesMin,
            m.ServesMax,
            ToDto(m.OptionGroups),
            m.Tags.Names(),
            m.SpiceLevel,
            m.Recommended,
            shown.SoldOut,
            shown.AvailableFrom is { } from ? ServingHours.Clock(from) : null,
            m.Photos
                .Where(p => p.Ready)
                .Select(p => new MenuPhotoDto(
                    urls.UrlOf(p, MenuPhotoSize.Thumbnail),
                    urls.UrlOf(p, MenuPhotoSize.Large)))
                .ToList());
    }

    /// <summary>Where phones download one size of a Menu photo, the same for Guests and the Menu editor.</summary>
    public static string UrlOf(this IMediaUrls urls, MenuItemPhoto photo, MenuPhotoSize size) =>
        urls.UrlOf(photo.KeyOf(size));

    /// <summary>A Category's Serving Hours, the same for Guests and the Menu editor.</summary>
    public static ServingHoursDto? ToDto(ServingHours? hours) =>
        hours is null ? null : new ServingHoursDto(ServingHours.Clock(hours.From), ServingHours.Clock(hours.Until));

    /// <summary>A Menu Item's Option Groups, the same for Guests and the Menu editor.</summary>
    public static IReadOnlyList<OptionGroupDto> ToDto(IEnumerable<OptionGroup> groups) =>
        groups
            .Select(g => new OptionGroupDto(
                g.Id,
                g.Name,
                g.PickSeveral,
                g.Required,
                g.MaxPicks,
                g.Options
                    .Select(o => new OptionDto(o.Id, o.Name, o.PriceAdditionPoisha, o.ServesMin, o.ServesMax))
                    .ToList()))
            .ToList();
}
