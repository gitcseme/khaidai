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
    /// <param name="Popular">Among the Restaurant's most ordered over the past week; a Sold Out one keeps the badge.</param>
    /// <param name="SoldOut">Sold Out for the rest of the business day: shown, but it can't be ordered.</param>
    /// <param name="AvailableFrom">Outside its Category's Serving Hours: when they start again, "HH:mm".</param>
    /// <param name="Photos">Those ready to show, in order: the first is its thumbnail on the Menu.</param>
    /// <param name="Video">Its video once it is ready to show, first in the detail page's gallery; null otherwise.</param>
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
        bool Popular,
        bool SoldOut,
        string? AvailableFrom,
        IReadOnlyList<MenuPhotoDto> Photos,
        MenuVideoDto? Video);

    /// <summary>A photo in the sizes Guests see: on the Menu row, and in the detail page's gallery.</summary>
    public sealed record MenuPhotoDto(string ThumbnailUrl, string LargeUrl);

    /// <summary>
    /// A video as Guests see it: its poster, how long it lasts, and two sizes, so a phone on mobile data can pick the
    /// smaller and say how much it will download before the Guest taps.
    /// </summary>
    public sealed record MenuVideoDto(string PosterUrl, double Seconds, MenuVideoFileDto Small, MenuVideoFileDto Large);

    /// <summary>One size of a video: an H.264 MP4 of <paramref name="Bytes"/>, its picture <paramref name="Width"/> × <paramref name="Height"/>.</summary>
    public sealed record MenuVideoFileDto(string Url, long Bytes, int Width, int Height);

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

    /// <summary>A Restaurant's public page: its profile, above the same Menu as at its Tables.</summary>
    /// <param name="Area">The Area it is in; null until its Manager picks one.</param>
    /// <param name="Phone">The number Guests tap to call, as the Restaurant wrote it; null for none.</param>
    /// <param name="LogoUrl">Its logo, 192 × 192; null for none.</param>
    /// <param name="CoverUrl">Its cover photo for the page, 640 × 336; null for none.</param>
    /// <param name="PreviewImageUrl">Its cover in the shape link previews show, 1200 × 630; null for none.</param>
    /// <param name="DefaultLanguage">"en" or "bn": the language the Restaurant shows Guests first.</param>
    public sealed record PublicRestaurantDto(
        Bilingual Name,
        string Slug,
        RestaurantEndpoints.AreaDto? Area,
        string? Address,
        string? Phone,
        string? OpeningHours,
        string? LogoUrl,
        string? CoverUrl,
        string? PreviewImageUrl,
        string DefaultLanguage,
        IReadOnlyList<MenuCategoryDto> Categories);

    public static void MapMenu(this IEndpointRouteBuilder app)
    {
        app.MapTableGroup().MapGet("/menu", async (string tableKey, GuestMenu guestMenu, IMediaUrls urls) =>
            ToDto(await guestMenu.AtTable(tableKey), urls));

        // The public link khaidai.app/r/<slug>, opened from anywhere: nothing is ordered from it.
        app.MapPublicRestaurantGroup().MapGet("", async (GuestMenu guestMenu, IMediaUrls urls) =>
            ToDto(await guestMenu.FromADistance(), urls));
    }

    private static MenuDto ToDto(GuestMenuView menu, IMediaUrls urls) => new(
        new Bilingual(menu.Restaurant.NameEn, menu.Restaurant.NameBn),
        menu.Table.Label,
        menu.Restaurant.DefaultLanguage.Code(),
        ToDto(menu.Categories, urls));

    private static PublicRestaurantDto ToDto(PublicMenuView menu, IMediaUrls urls)
    {
        var r = menu.Restaurant;

        return new PublicRestaurantDto(
            new Bilingual(r.NameEn, r.NameBn),
            r.Slug,
            menu.Area is { } area ? RestaurantEndpoints.ToDto(area) : null,
            r.Address,
            r.Phone,
            r.OpeningHours,
            RestaurantEndpoints.UrlOf(r, ProfilePhoto.Logo, ProfilePhoto.LogoSize, urls),
            RestaurantEndpoints.UrlOf(r, ProfilePhoto.Cover, ProfilePhoto.CoverSize, urls),
            RestaurantEndpoints.UrlOf(r, ProfilePhoto.Cover, ProfilePhoto.PreviewSize, urls),
            r.DefaultLanguage.Code(),
            ToDto(menu.Categories, urls));
    }

    private static List<MenuCategoryDto> ToDto(IReadOnlyList<GuestSection> sections, IMediaUrls urls) =>
        sections
            .Select(c => new MenuCategoryDto(
                c.Category.Id,
                c.Category.Name,
                ToDto(c.Category.ServingHours),
                c.Items.Select(i => ToDto(i, urls)).ToList(),
                c.Category.Colour))
            .ToList();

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
            m.Popular,
            shown.SoldOut,
            shown.AvailableFrom is { } from ? ServingHours.Clock(from) : null,
            m.Photos
                .Where(p => p.Ready)
                .Select(p => new MenuPhotoDto(
                    urls.UrlOf(p, MenuPhotoSize.Thumbnail),
                    urls.UrlOf(p, MenuPhotoSize.Large)))
                .ToList(),
            m.Video is { Ready: true } video && urls.PosterUrlOf(video) is { } poster
                ? new MenuVideoDto(
                    poster,
                    video.Seconds,
                    ToDto(video, MenuVideoSize.Small, urls),
                    ToDto(video, MenuVideoSize.Large, urls))
                : null);
    }

    private static MenuVideoFileDto ToDto(MenuItemVideo video, VideoSize size, IMediaUrls urls)
    {
        var made = video.Made(size);

        return new MenuVideoFileDto(urls.UrlOf(video.KeyOf(size)), made.Bytes, made.Width, made.Height);
    }

    /// <summary>Where phones download one size of a Menu photo, the same for Guests and the Menu editor.</summary>
    public static string UrlOf(this IMediaUrls urls, MenuItemPhoto photo, MenuPhotoSize size) =>
        urls.UrlOf(photo.KeyOf(size));

    /// <summary>Where phones download a Menu video's current poster; null until the worker has made one.</summary>
    public static string? PosterUrlOf(this IMediaUrls urls, MenuItemVideo video) =>
        video.PosterMadeAtMs is { } at ? urls.UrlOf(video.PosterKeyAt(at)) : null;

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
