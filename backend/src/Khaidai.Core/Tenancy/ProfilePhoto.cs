namespace Khaidai.Core.Tenancy;

/// <summary>One size made of a profile photo, in WebP.</summary>
public sealed record ProfilePhotoSize(string Name, int Width, int Height, int Quality);

/// <summary>
/// A photo on a Restaurant's public page, its logo or its cover, in the sizes made of it as it is uploaded. Each
/// upload has its own folder, so a URL always shows the same photo and phones may cache it for good.
/// </summary>
/// <param name="UploadOf">The Restaurant's current upload of this photo; null for none.</param>
/// <param name="SetUpload">Puts an upload, or none, in the photo's place on the Restaurant.</param>
public sealed record ProfilePhoto(
    string Folder,
    IReadOnlyList<ProfilePhotoSize> Sizes,
    Func<Restaurant, Guid?> UploadOf,
    Action<Restaurant, Guid?> SetUpload)
{
    /// <summary>Square, beside the Restaurant's name.</summary>
    public static readonly ProfilePhotoSize LogoSize = new("logo", 192, 192, 80);

    /// <summary>Across the top of the public page, on a phone.</summary>
    public static readonly ProfilePhotoSize CoverSize = new("cover", 640, 336, 72);

    /// <summary>The image a link preview shows, on Facebook or in a chat: the shape they expect.</summary>
    public static readonly ProfilePhotoSize PreviewSize = new("preview", 1200, 630, 78);

    public static readonly ProfilePhoto Logo = new("logo", [LogoSize], r => r.LogoId, (r, id) => r.LogoId = id);

    public static readonly ProfilePhoto Cover =
        new("cover", [CoverSize, PreviewSize], r => r.CoverId, (r, id) => r.CoverId = id);

    /// <summary>The largest of its sizes: an upload must be at least this big.</summary>
    public ProfilePhotoSize Largest => Sizes.MaxBy(s => s.Width * s.Height)!;

    /// <summary>The media key of one size of one upload.</summary>
    public string KeyOf(Guid restaurantId, Guid uploadId, ProfilePhotoSize size) =>
        $"restaurants/{restaurantId:N}/{Folder}/{uploadId:N}/{size.Name}.webp";

    /// <summary>Every media key one upload has.</summary>
    public IEnumerable<string> KeysOf(Guid restaurantId, Guid uploadId) =>
        Sizes.Select(size => KeyOf(restaurantId, uploadId, size));

    /// <summary>The media key of one size of the Restaurant's current upload; null when it has none.</summary>
    public string? KeyOf(Restaurant restaurant, ProfilePhotoSize size) =>
        UploadOf(restaurant) is { } upload ? KeyOf(restaurant.Id, upload, size) : null;
}
