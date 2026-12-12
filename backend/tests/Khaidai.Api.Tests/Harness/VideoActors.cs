using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Khaidai.Api.Tests.Harness;

/// <summary>A video as a browser sends or a phone receives it: its bytes, and what kind of video they are.</summary>
public sealed record VideoFile(byte[] Bytes, string ContentType);

/// <summary>What ffprobe reads from a video: its picture's codec and size, and how long it lasts.</summary>
public sealed record VideoProbe(string Codec, int Width, int Height, double Seconds, bool HasAudio);

/// <summary>
/// Short clips of dishes, as a Manager's phone sends them once the Menu editor has trimmed them, made and read with
/// the same ffmpeg in Docker that the harness gives the backend (<see cref="FfmpegImage"/>).
/// </summary>
public static class Videos
{
    /// <summary>The ffmpeg the backend runs in tests, and the harness makes and reads clips with.</summary>
    public const string FfmpegImage = "jrottenberg/ffmpeg:7.1-alpine";

    private static readonly ConcurrentDictionary<string, Lazy<Task<VideoFile>>> Made = new();

    /// <summary>
    /// A phone-like clip: a moving test picture with a tone, H.264 and AAC in MP4. Made once per run for each shape.
    /// </summary>
    public static Task<VideoFile> Clip(double seconds = 4, int width = 1280, int height = 720) =>
        Made.GetOrAdd(
            $"{seconds}-{width}x{height}",
            _ => new Lazy<Task<VideoFile>>(() => Make(seconds, width, height))).Value;

    /// <summary>A file that says it is a video but isn't one.</summary>
    public static VideoFile NotAVideo => new("just some text"u8.ToArray(), "video/mp4");

    private static async Task<VideoFile> Make(double seconds, int width, int height)
    {
        var length = seconds.ToString(CultureInfo.InvariantCulture);
        var bytes = await InScratch(async dir =>
        {
            await Run(dir, "ffmpeg",
                "-hide_banner", "-loglevel", "error",
                "-f", "lavfi", "-i", $"testsrc2=size={width}x{height}:rate=30",
                "-f", "lavfi", "-i", "sine=frequency=330",
                "-t", length, "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-shortest", "clip.mp4");

            return await File.ReadAllBytesAsync(Path.Combine(dir, "clip.mp4"));
        });

        return new VideoFile(bytes, "video/mp4");
    }

    /// <summary>Reads a downloaded video's picture and length with ffprobe.</summary>
    public static Task<VideoProbe> Probe(this VideoFile video) => InScratch(async dir =>
    {
        await File.WriteAllBytesAsync(Path.Combine(dir, "video"), video.Bytes);
        var json = await Run(dir, "ffprobe",
            "-v", "error", "-show_entries", "format=duration:stream=codec_type,codec_name,width,height",
            "-of", "json", "video");

        using var doc = JsonDocument.Parse(json);
        var streams = doc.RootElement.GetProperty("streams").EnumerateArray().ToList();
        var picture = streams.Single(s => s.GetProperty("codec_type").GetString() == "video");

        return new VideoProbe(
            picture.GetProperty("codec_name").GetString()!,
            picture.GetProperty("width").GetInt32(),
            picture.GetProperty("height").GetInt32(),
            double.Parse(doc.RootElement.GetProperty("format").GetProperty("duration").GetString()!, CultureInfo.InvariantCulture),
            streams.Any(s => s.GetProperty("codec_type").GetString() == "audio"));
    });

    /// <summary>The video at this URL, as a phone downloads it.</summary>
    public static async Task<VideoFile> DownloadVideo(this HttpClient http, string url)
    {
        var response = await http.GetAsync(url);
        response.EnsureSuccessStatusCode();

        return new VideoFile(
            await response.Content.ReadAsByteArrayAsync(),
            response.Content.Headers.ContentType?.MediaType ?? "");
    }

    private static async Task<T> InScratch<T>(Func<string, Task<T>> work)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"khaidai-test-video-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            return await work(dir);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static async Task<string> Run(string dir, string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in (string[])["run", "--rm", "-v", $"{dir}:/work", "-w", "/work", "--entrypoint", tool, FfmpegImage, .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return process.ExitCode == 0
            ? await output
            : throw new InvalidOperationException($"{tool} failed: {await errors}");
    }
}
