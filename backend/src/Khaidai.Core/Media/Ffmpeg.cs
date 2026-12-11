using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Khaidai.Core.Media;

/// <summary>What ffprobe reads from an uploaded video: the size of its picture, upright, and how long it lasts.</summary>
public sealed record VideoInfo(int Width, int Height, double Seconds);

/// <summary>
/// One size to make of a video: an H.264 MP4 whose shorter side is <see cref="ShortSide"/> pixels at most, at the
/// quality <see cref="Crf"/> sets (lower is sharper and larger).
/// </summary>
public sealed record VideoSize(string Name, int ShortSide, int Crf);

/// <summary>A size made of a video: its bytes, and the size of its picture.</summary>
public sealed record MadeVideo(VideoSize Size, byte[] Content, int Width, int Height);

/// <summary>
/// Runs ffmpeg and ffprobe on videos, in a scratch folder of their own, with paths relative to it. On a server they
/// are installed (<c>apt-get install ffmpeg</c>); in development and tests they run in Docker
/// (<c>Media:Ffmpeg:DockerImage</c>), so a Windows or Mac machine needs nothing but Docker.
/// </summary>
/// <param name="dockerImage">An image whose PATH has ffmpeg and ffprobe; null runs the installed ones.</param>
public sealed class Ffmpeg(string? dockerImage)
{
    /// <summary>The longest any one run may take, so a stuck run can't hold the worker for ever.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    /// <summary>What ffprobe reads from these bytes; null when they aren't a video it can read.</summary>
    public Task<VideoInfo?> Probe(byte[] video, CancellationToken cancellationToken = default) =>
        InScratch(async dir =>
        {
            await File.WriteAllBytesAsync(Path.Combine(dir, "video"), video, cancellationToken);
            var run = await Run(dir, "ffprobe", cancellationToken,
                "-v", "error",
                "-select_streams", "v:0",
                "-show_entries", "stream=width,height:stream_side_data=rotation:format=duration",
                "-of", "json",
                "video");

            return run.ExitCode == 0 ? Read(run.Output) : null;
        });

    /// <summary>
    /// The <paramref name="sizes"/> of the video in one run: H.264 and AAC in MP4, ready to play as soon as they start
    /// to download, turned upright, never larger than the original.
    /// </summary>
    public Task<IReadOnlyList<MadeVideo>> MakeSizes(
        byte[] original,
        IReadOnlyList<VideoSize> sizes,
        CancellationToken cancellationToken = default) =>
        InScratch<IReadOnlyList<MadeVideo>>(async dir =>
        {
            await File.WriteAllBytesAsync(Path.Combine(dir, "original"), original, cancellationToken);

            List<string> arguments = ["-v", "error", "-y", "-i", "original"];
            foreach (var size in sizes)
            {
                arguments.AddRange(
                [
                    "-map", "0:v:0", "-map", "0:a:0?",
                    "-vf", ScaleTo(size.ShortSide),
                    "-c:v", "libx264", "-preset", "veryfast", "-profile:v", "main", "-crf", $"{size.Crf}",
                    "-pix_fmt", "yuv420p",
                    "-c:a", "aac", "-b:a", "96k", "-ac", "2",
                    "-movflags", "+faststart",
                    $"{size.Name}.mp4",
                ]);
            }

            (await Run(dir, "ffmpeg", cancellationToken, [.. arguments])).ThrowIfFailed("ffmpeg");

            var made = new List<MadeVideo>();
            foreach (var size in sizes)
            {
                var content = await File.ReadAllBytesAsync(Path.Combine(dir, $"{size.Name}.mp4"), cancellationToken);
                var info = await Probe(content, cancellationToken)
                    ?? throw new InvalidOperationException($"ffmpeg made a {size.Name} that ffprobe can't read.");
                made.Add(new MadeVideo(size, content, info.Width, info.Height));
            }

            return made;
        });

    /// <summary>The picture <paramref name="atSeconds"/> into the video, as a JPEG the size of the video.</summary>
    public Task<byte[]> Frame(byte[] video, double atSeconds, CancellationToken cancellationToken = default) =>
        InScratch(async dir =>
        {
            await File.WriteAllBytesAsync(Path.Combine(dir, "video"), video, cancellationToken);
            (await Run(dir, "ffmpeg", cancellationToken,
                "-v", "error", "-y",
                "-ss", atSeconds.ToString("0.###", CultureInfo.InvariantCulture),
                "-i", "video",
                "-frames:v", "1", "-q:v", "3",
                "frame.jpg")).ThrowIfFailed("ffmpeg");

            // Asked for a moment past the last picture, ffmpeg writes none.
            var frame = Path.Combine(dir, "frame.jpg");
            return File.Exists(frame)
                ? await File.ReadAllBytesAsync(frame, cancellationToken)
                : throw new InvalidOperationException($"The video has no picture {atSeconds} s in.");
        });

    /// <summary>
    /// The shorter side to <paramref name="shortSide"/> pixels, or left as it is when it is shorter already, and the
    /// other in proportion; both even, as H.264 needs.
    /// </summary>
    private static string ScaleTo(int shortSide) =>
        $"scale=w='if(gte(iw,ih),-2,trunc(min({shortSide},iw)/2)*2)':h='if(gte(iw,ih),trunc(min({shortSide},ih)/2)*2,-2)'";

    private static VideoInfo? Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0
            || !doc.RootElement.TryGetProperty("format", out var format)
            || !format.TryGetProperty("duration", out var duration)
            || !double.TryParse(duration.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        var stream = streams[0];
        if (!stream.TryGetProperty("width", out var width) || !stream.TryGetProperty("height", out var height))
        {
            return null;
        }

        // A phone filming upright stores the picture on its side, with a rotation to apply.
        var turned = stream.TryGetProperty("side_data_list", out var sideData)
            && sideData.EnumerateArray().Any(d => d.TryGetProperty("rotation", out var r) && Math.Abs(r.GetInt32()) % 180 == 90);

        return turned
            ? new VideoInfo(height.GetInt32(), width.GetInt32(), seconds)
            : new VideoInfo(width.GetInt32(), height.GetInt32(), seconds);
    }

    private static async Task<T> InScratch<T>(Func<string, Task<T>> work)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"khaidai-ffmpeg-{Guid.NewGuid():N}");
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

    private async Task<ToolRun> Run(string dir, string tool, CancellationToken cancellationToken, params string[] arguments)
    {
        var start = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = dir,
        };

        if (dockerImage is null)
        {
            start.FileName = tool;
        }
        else
        {
            start.FileName = "docker";
            foreach (var argument in (string[])["run", "--rm", "-v", $"{dir}:/work", "-w", "/work", "--entrypoint", tool, dockerImage])
            {
                start.ArgumentList.Add(argument);
            }
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"Couldn't start {start.FileName}.");
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return new ToolRun(process.ExitCode, await output, await errors);
    }

    private sealed record ToolRun(int ExitCode, string Output, string Errors)
    {
        public void ThrowIfFailed(string tool)
        {
            if (ExitCode != 0)
            {
                throw new InvalidOperationException($"{tool} failed ({ExitCode}): {Errors.Trim()}");
            }
        }
    }
}
