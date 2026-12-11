using SkiaSharp;

namespace Khaidai.Core.Media;

/// <summary>The size of an image, as its file says.</summary>
public sealed record ImageSize(int Width, int Height)
{
    public long Pixels => (long)Width * Height;
}

/// <summary>Reads uploaded images and makes resized copies of them in a modern format.</summary>
public static class Images
{
    /// <summary>
    /// The size the image in these bytes says it has, read from its header alone, so a small file claiming a huge
    /// image costs nothing; null when they aren't an image Khaidai knows.
    /// </summary>
    public static ImageSize? SizeOf(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);

        return codec is null ? null : new ImageSize(codec.Info.Width, codec.Info.Height);
    }

    /// <summary>
    /// Whether the image decodes in full, so the worker can make sizes of it later. Decoding takes memory in
    /// proportion to its pixels: check <see cref="SizeOf"/> first.
    /// </summary>
    public static bool Decodes(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        using var bitmap = codec is null ? null : SKBitmap.Decode(codec);

        return bitmap is not null;
    }

    /// <summary>The image at its own size, as WebP at <paramref name="quality"/> (0–100).</summary>
    public static byte[] AsWebp(byte[] original, int quality)
    {
        using var image = SKImage.FromEncodedData(original)
            ?? throw new ArgumentException("These bytes aren't an image Khaidai can read.", nameof(original));
        using var webp = image.Encode(SKEncodedImageFormat.Webp, quality);

        return webp.ToArray();
    }

    /// <summary>
    /// The image filling exactly <paramref name="width"/> × <paramref name="height"/>, cropped around its centre
    /// where its shape differs, as WebP at <paramref name="quality"/> (0–100).
    /// </summary>
    public static byte[] CoverAsWebp(byte[] original, int width, int height, int quality)
    {
        using var image = SKImage.FromEncodedData(original)
            ?? throw new ArgumentException("These bytes aren't an image Khaidai can read.", nameof(original));

        var scale = Math.Max((float)width / image.Width, (float)height / image.Height);
        var cropWidth = width / scale;
        var cropHeight = height / scale;
        var crop = SKRect.Create((image.Width - cropWidth) / 2, (image.Height - cropHeight) / 2, cropWidth, cropHeight);

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.DrawImage(image, crop, SKRect.Create(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));

        using var resized = surface.Snapshot();
        using var webp = resized.Encode(SKEncodedImageFormat.Webp, quality);

        return webp.ToArray();
    }
}
