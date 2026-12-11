using System.Text.RegularExpressions;

namespace Khaidai.Core.Media;

/// <summary>
/// Where uploaded media and the sizes made from it are kept: object storage in production, a folder in
/// development and tests. Hosting is undecided, so nothing outside this interface knows which. A key is a path of
/// lowercase segments, such as "restaurants/…/menu-photos/…/thumbnail.webp"; its extension says what it holds.
/// </summary>
public interface IMediaStore
{
    /// <summary>Stores <paramref name="content"/> under <paramref name="key"/>, replacing whatever was there.</summary>
    Task Put(string key, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>What is stored under <paramref name="key"/>, for reading; null when nothing is.</summary>
    Task<Stream?> Open(string key, CancellationToken cancellationToken = default);

    /// <summary>Removes what is stored under <paramref name="key"/>, if anything is.</summary>
    Task Delete(string key, CancellationToken cancellationToken = default);
}

/// <summary>What media keys look like, and what kind of file each one names.</summary>
public static partial class MediaKeys
{
    /// <summary>
    /// Lowercase letters and digits, in segments joined by single "/", ".", "-" or "_": never "..", a leading "/" or
    /// a backslash, so a key can't step outside the store.
    /// </summary>
    public static bool IsWellFormed(string key) => key.Length <= 300 && KeyPattern().IsMatch(key);

    /// <summary>Each kind of media Khaidai keeps, by the extension its keys end in.</summary>
    private static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        [".jpg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".mp4"] = "video/mp4",
        [".mov"] = "video/quicktime",
        [".webm"] = "video/webm",
    };

    /// <summary>The media type a key's extension says it holds; null for an extension media never has.</summary>
    public static string? ContentTypeOf(string key) => ContentTypes.GetValueOrDefault(Path.GetExtension(key));

    /// <summary>The extension a key gets for this media type; null for a type media is never stored as.</summary>
    public static string? ExtensionOf(string contentType) =>
        ContentTypes.FirstOrDefault(type => type.Value == contentType).Key;

    [GeneratedRegex("^[a-z0-9]+([/._-][a-z0-9]+)*$")]
    private static partial Regex KeyPattern();
}

/// <summary>The media store as a folder on this machine, for development and tests.</summary>
public sealed class LocalMediaStore(string root) : IMediaStore
{
    public async Task Put(string key, byte[] content, CancellationToken cancellationToken = default)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written aside, then moved into place, so nobody reads half a file.
        var partial = $"{path}.{Guid.NewGuid():N}.partial";
        await File.WriteAllBytesAsync(partial, content, cancellationToken);
        File.Move(partial, path, overwrite: true);
    }

    public Task<Stream?> Open(string key, CancellationToken cancellationToken = default)
    {
        if (!MediaKeys.IsWellFormed(key))
        {
            return Task.FromResult<Stream?>(null);
        }

        try
        {
            return Task.FromResult<Stream?>(File.OpenRead(PathOf(key)));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // Never stored, or deleted a moment ago.
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task Delete(string key, CancellationToken cancellationToken = default)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string PathOf(string key) =>
        MediaKeys.IsWellFormed(key)
            ? Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar))
            : throw new ArgumentException($"'{key}' isn't a well-formed media key.", nameof(key));
}
