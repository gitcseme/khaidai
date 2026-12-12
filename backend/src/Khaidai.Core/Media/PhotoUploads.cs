namespace Khaidai.Core.Media;

/// <summary>
/// The rules every uploaded photo meets, whatever it is for: an image Khaidai can read, small enough to take, and
/// big enough for the largest size made of it. The browser crops and compresses a photo before it is sent.
/// </summary>
public static class PhotoUploads
{
    /// <summary>The largest upload: far above what the browser sends after compressing, far below a raw photo.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>The most pixels a photo may have: more than any phone camera takes, and safe to decode.</summary>
    public const long MaxPixels = 50_000_000;

    private static readonly Refusal Unreadable =
        Refusal.Invalid("That file isn't a photo Khaidai can read. Use a JPEG, PNG or WebP image.");

    /// <summary>
    /// The extension to keep the photo under, if it meets the rules and is at least
    /// <paramref name="minWidth"/> × <paramref name="minHeight"/>; otherwise why not.
    /// </summary>
    public static Outcome<string> Check(byte[] content, string? contentType, int minWidth, int minHeight)
    {
        if (contentType is null || !contentType.StartsWith("image/") || MediaKeys.ExtensionOf(contentType) is not { } extension)
        {
            return Refusal.Invalid("A photo is a JPEG, PNG or WebP image.");
        }

        if (content.Length > MaxBytes)
        {
            return Refusal.Invalid($"A photo is at most {MaxBytes / 1024 / 1024} MB.");
        }

        if (Images.SizeOf(content) is not { } size)
        {
            return Unreadable;
        }

        // Checked before it is decoded: a small file can claim a huge image, which would take gigabytes to decode.
        if (size.Pixels > MaxPixels)
        {
            return Refusal.Invalid($"A photo is at most {MaxPixels / 1_000_000} megapixels.");
        }

        if (size.Width < minWidth || size.Height < minHeight)
        {
            return Refusal.Invalid($"A photo is at least {minWidth} × {minHeight} pixels, so it stays sharp.");
        }

        return Images.Decodes(content) ? extension : Unreadable;
    }
}
