using System.Net.Http.Json;
using SkiaSharp;

namespace Khaidai.Api.Tests.Harness;

/// <summary>What Khaidai Admin sets for a Restaurant's media.</summary>
/// <param name="VideoAllowed">Whether its Menu Items may have a video; off until Khaidai Admin turns it on.</param>
public sealed record MediaLimitsDto(int MaxPhotosPerMenuItem, bool VideoAllowed = false);

/// <summary>A photo as a browser sends or a phone receives it: its bytes, and what kind of image they are.</summary>
public sealed record PhotoFile(byte[] Bytes, string ContentType)
{
    /// <summary>Its size and format, read from the bytes themselves.</summary>
    public (int Width, int Height, SKEncodedImageFormat Format) Read()
    {
        using var codec = SKCodec.Create(new MemoryStream(Bytes))
            ?? throw new InvalidOperationException("These bytes aren't an image.");

        return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
    }
}

/// <summary>Photos of dishes, as a Manager's phone sends them once the Menu editor has cropped and compressed them.</summary>
public static class Photos
{
    /// <summary>A photo-like JPEG: a warm gradient with a few round shapes on it, like a plate of food.</summary>
    public static PhotoFile Dish(int width = 1440, int height = 1080)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var background = new SKPaint();
        background.Shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0),
            new SKPoint(width, height),
            [new SKColor(0xF4, 0xA2, 0x61), new SKColor(0x8D, 0x3B, 0x1E)],
            SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, background);

        var random = new Random(width * 31 + height);
        using var plate = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 12; i++)
        {
            plate.Color = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            canvas.DrawCircle(random.Next(width), random.Next(height), random.Next(width / 20, width / 6), plate);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 85);

        return new PhotoFile(jpeg.ToArray(), "image/jpeg");
    }

    /// <summary>A file that says it is a photo but isn't one.</summary>
    public static PhotoFile NotAPhoto => new("just some text"u8.ToArray(), "image/jpeg");

    /// <summary>
    /// A tiny PNG whose header claims a huge image (20000 × 20000 pixels): decoding it would take gigabytes, so
    /// Khaidai has to refuse it from the header alone.
    /// </summary>
    public static PhotoFile ClaimingHugeSize()
    {
        var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0), 20_000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 20_000);
        header[8] = 8; // bits per channel
        header[9] = 2; // RGB
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]);
        Chunk(png, "IEND", []);

        return new PhotoFile(png.ToArray(), "image/png");
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        var length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        png.Write(typeBytes);
        png.Write(data);

        var crc = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32([.. typeBytes, .. data]));
        png.Write(crc);
    }

    /// <summary>The CRC every PNG chunk ends with.</summary>
    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>The photo at this URL, as a phone downloads it.</summary>
    public static async Task<PhotoFile> Download(this HttpClient http, string url)
    {
        var response = await http.GetAsync(url);
        response.EnsureSuccessStatusCode();

        return new PhotoFile(
            await response.Content.ReadAsByteArrayAsync(),
            response.Content.Headers.ContentType?.MediaType ?? "");
    }
}

public static class MediaLimitsScreens
{
    public static Task<HttpResponseMessage> SetMediaLimits(this AdminDevice device, string slug, int maxPhotosPerMenuItem) =>
        device.Http.PutMediaLimits(slug, maxPhotosPerMenuItem);

    public static Task<HttpResponseMessage> SetMediaLimits(this AdminDevice device, string slug, MediaLimitsDto limits) =>
        device.Http.PutAsJsonAsync(MediaLimitsPath(slug), limits);

    /// <summary>Khaidai Admin lets the Restaurant's Menu Items have a video, keeping its photo limit.</summary>
    public static async Task AllowVideo(this AdminDevice device, string slug, bool allowed = true) =>
        (await device.SetMediaLimits(slug, (await device.MediaLimits(slug)) with { VideoAllowed = allowed }))
            .EnsureSuccessStatusCode();

    /// <summary>Sets the media limits from any device, signed in as anyone, to see who may.</summary>
    public static Task<HttpResponseMessage> PutMediaLimits(this HttpClient http, string slug, int maxPhotosPerMenuItem) =>
        http.PutAsJsonAsync(MediaLimitsPath(slug), new MediaLimitsDto(maxPhotosPerMenuItem));

    public static async Task<MediaLimitsDto> MediaLimits(this AdminDevice device, string slug) =>
        (await device.Http.GetFromJsonAsync<MediaLimitsDto>(MediaLimitsPath(slug)))!;

    private static string MediaLimitsPath(string slug) => $"{AdminDevice.RestaurantsPath}/{slug}/media-limits";
}
