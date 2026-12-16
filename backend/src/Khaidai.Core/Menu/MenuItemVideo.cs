using Khaidai.Core.Media;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>
/// The sizes the worker makes of every Menu video, as H.264 MP4: 360p for phones on mobile data, and 480p for phones
/// on a fast connection.
/// </summary>
public static class MenuVideoSize
{
    public static readonly VideoSize Small = new("360p", 360, 28);

    public static readonly VideoSize Large = new("480p", 480, 27);

    public static readonly IReadOnlyList<VideoSize> All = [Small, Large];
}

/// <summary>One size the worker made of a video: its picture's width and height, and how much a Guest downloads.</summary>
public sealed class MadeVideoFile
{
    public int Width { get; set; }

    public int Height { get; set; }

    public long Bytes { get; set; }
}

/// <summary>
/// The one short video a Menu Item may have, as a Manager filmed it and the browser trimmed it. Guests see it, first
/// in the detail page's gallery, once the worker has made its sizes (<see cref="MenuVideoSize.All"/>) and its poster.
/// </summary>
public sealed class MenuItemVideo : Entity, IRestaurantOwned
{
    /// <summary>The longest video a Menu Item may have; the browser trims longer ones.</summary>
    public const int MostSeconds = 15;

    public Guid RestaurantId { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>
    /// The media key of the video as uploaded, kept only until its sizes and first poster are made from it; null once
    /// it is deleted (<see cref="DeleteMenuVideoOriginals"/>). Later posters come from the 480p size, and a size added
    /// later can't be made of a video whose original is gone.
    /// </summary>
    public required string? OriginalKey { get; set; }

    /// <summary>How long it lasts, as ffprobe read it on upload.</summary>
    public double Seconds { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>When the worker made its sizes and first poster; null until then, and Guests don't see it.</summary>
    public DateTimeOffset? SizesMadeAt { get; set; }

    public bool Ready => SizesMadeAt is not null;

    /// <summary>Its 360p size, once made.</summary>
    public MadeVideoFile Small { get; set; } = new();

    /// <summary>Its 480p size, once made.</summary>
    public MadeVideoFile Large { get; set; } = new();

    /// <summary>The moment the poster shows, in milliseconds from the start; a Manager can pick another.</summary>
    public int PosterAtMs { get; set; }

    /// <summary>The moment the current poster shows; null until the worker makes one, and behind after a change.</summary>
    public int? PosterMadeAtMs { get; set; }

    /// <summary>Whether the worker has a poster to make: the first, or one at the moment a Manager picked since.</summary>
    public bool PosterDue => PosterMadeAtMs != PosterAtMs;

    /// <summary>What the worker made of one of its sizes.</summary>
    public MadeVideoFile Made(VideoSize size) => size == MenuVideoSize.Small ? Small : Large;

    /// <summary>The media key of one of its sizes.</summary>
    public string KeyOf(VideoSize size) => $"{Folder(RestaurantId, Id)}/{size.Name}.mp4";

    /// <summary>
    /// The media key of its poster at a moment: each moment has its own, since a key never changes what it holds and
    /// phones keep it for good.
    /// </summary>
    public string PosterKeyAt(int atMs) => $"{Folder(RestaurantId, Id)}/poster-{atMs}.webp";

    /// <summary>
    /// The media key of what the worker makes from next: the original until the sizes are made, so it is kept until
    /// then, and the 480p size for every poster after.
    /// </summary>
    public string SourceKey => Ready ? KeyOf(MenuVideoSize.Large) : OriginalKey!;

    /// <summary>
    /// Every media key it may have: the original until it is deleted, each size, and the poster made and the one due.
    /// </summary>
    public IEnumerable<string> Keys =>
        MenuVideoSize.All.Select(KeyOf)
            .Append(PosterKeyAt(PosterAtMs))
            .Concat(OriginalKey is { } original ? [original] : [])
            .Concat(PosterMadeAtMs is { } at && at != PosterAtMs ? [PosterKeyAt(at)] : []);

    /// <summary>Where a video's original, while kept, its sizes and its posters are: under its Restaurant, with its other media.</summary>
    public static string Folder(Guid restaurantId, Guid videoId) => $"restaurants/{restaurantId:N}/menu-videos/{videoId:N}";
}
