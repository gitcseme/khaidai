using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>
/// One size the worker makes of every Menu photo, in WebP: the Menu row's thumbnail (about 15–30 KB) and the
/// detail page's gallery photo. Both have the Menu's fixed 4:3 shape.
/// </summary>
public sealed record MenuPhotoSize(string Name, int Width, int Height, int Quality)
{
    public static readonly MenuPhotoSize Thumbnail = new("thumbnail", 320, 240, 70);

    public static readonly MenuPhotoSize Large = new("large", 960, 720, 78);

    public static readonly IReadOnlyList<MenuPhotoSize> All = [Thumbnail, Large];
}

/// <summary>
/// A photo of a Menu Item, as a Manager uploaded it from their phone. Guests see it once the worker has made its
/// sizes; a Menu Item's first photo is its thumbnail on the Menu.
/// </summary>
public sealed class MenuItemPhoto : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>Where it comes among the Menu Item's photos; the first is the thumbnail.</summary>
    public int Position { get; set; }

    /// <summary>The media key of the photo as uploaded, kept to make sizes from.</summary>
    public required string OriginalKey { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>When the worker made its sizes; null until then, and Guests don't see it.</summary>
    public DateTimeOffset? SizesMadeAt { get; set; }

    public bool Ready => SizesMadeAt is not null;

    /// <summary>The media key of one of its sizes.</summary>
    public string KeyOf(MenuPhotoSize size) => $"{Folder(RestaurantId, Id)}/{size.Name}.webp";

    /// <summary>Every media key it has: the original and each size.</summary>
    public IEnumerable<string> Keys => MenuPhotoSize.All.Select(KeyOf).Prepend(OriginalKey);

    /// <summary>Where a photo's original and sizes are kept: under its Restaurant, so a Restaurant's media stays together.</summary>
    public static string Folder(Guid restaurantId, Guid photoId) => $"restaurants/{restaurantId:N}/menu-photos/{photoId:N}";
}
