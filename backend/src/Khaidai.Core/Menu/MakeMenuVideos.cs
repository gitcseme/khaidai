using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// Makes the sizes (<see cref="MenuVideoSize.All"/>) and the poster of every newly uploaded Menu video, and a new
/// poster when a Manager picks another moment; Guests see a video once its sizes are made.
/// </summary>
/// <remarks>
/// Transcoding takes a while, and the next run starts every few seconds, so each video is made in a transaction of its
/// own that locks its row, skipping a video another run has locked: no video is made twice. A Manager removing a
/// video, or picking its poster, waits for that one video at most. Files go only once their row's change is committed,
/// so a failed run never leaves a row pointing at a deleted file.
/// </remarks>
public sealed class MakeMenuVideos(
    IDbContextFactory<KhaidaiDb> units,
    IMediaStore store,
    Ffmpeg ffmpeg,
    TimeProvider clock,
    ILogger<MakeMenuVideos> logger)
    : IScheduledJob
{
    /// <summary>The poster's WebP quality (0–100): it shows full width before a Guest taps.</summary>
    private const int PosterQuality = 78;

    public string Name => "make-menu-videos";

    // As often as the worker checks for due jobs, so a Manager waits seconds, not minutes, to see their video.
    public string Cron => "*/5 * * * * *";

    public async Task Run(CancellationToken cancellationToken)
    {
        List<Guid> restaurantIds;
        await using (var lookup = await units.CreateDbContextAsync(cancellationToken))
        {
            // Unscoped, row-level security shows no video: the function finds the Restaurants with one to make.
            restaurantIds = await lookup.Database
                .SqlQuery<Guid>($"SELECT khaidai_restaurants_with_unready_menu_videos() AS \"Value\"")
                .ToListAsync(cancellationToken);
        }

        foreach (var restaurantId in restaurantIds)
        {
            await using var db = await units.CreateDbContextAsync(cancellationToken);
            await db.ScopeTo(restaurantId);
            var due = await db.MenuItemVideos
                .Where(v => v.SizesMadeAt == null || v.PosterMadeAtMs != v.PosterAtMs)
                .Select(v => v.Id)
                .ToListAsync(cancellationToken);

            foreach (var videoId in due)
            {
                try
                {
                    await Make(db, videoId, cancellationToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Such as the database going away: the video stays due, and the next run tries again.
                    logger.LogError(e, "Menu video {VideoId} wasn't made; the next run tries again.", videoId);
                }
                finally
                {
                    db.ChangeTracker.Clear();
                }
            }
        }
    }

    /// <summary>Makes what one video is due, unless another run has it, or it was removed or made meanwhile.</summary>
    private async Task Make(KhaidaiDb db, Guid videoId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await db.Database
            .SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM "MenuItemVideos"
                WHERE "Id" = {videoId} AND ("SizesMadeAt" IS NULL OR "PosterMadeAtMs" IS DISTINCT FROM "PosterAtMs")
                FOR UPDATE SKIP LOCKED
                """)
            .AnyAsync(cancellationToken);
        if (!locked)
        {
            return;
        }

        var video = await db.MenuItemVideos.SingleAsync(v => v.Id == videoId, cancellationToken);
        var source = await Read(video.Ready ? video.KeyOf(MenuVideoSize.Large) : video.OriginalKey, cancellationToken);
        if (source is null)
        {
            logger.LogError("Menu video {VideoId} lost its files, so it is removed.", video.Id);
            await Discard(db, video, cancellationToken);
            return;
        }

        var oldPoster = video.PosterMadeAtMs;
        try
        {
            if (!video.Ready)
            {
                source = await MakeSizes(video, source, cancellationToken);
            }

            await MakePoster(video, source, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException && video.Ready && oldPoster is { } kept)
        {
            // Only the new poster failed: Guests keep the one they have.
            logger.LogError(e, "Menu video {VideoId} couldn't get its new poster, so it keeps its old one.", video.Id);
            video.PosterAtMs = kept;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Menu video {VideoId} couldn't be made, so it is removed.", video.Id);
            await Discard(db, video, cancellationToken);
            return;
        }

        video.SizesMadeAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (oldPoster is { } old && old != video.PosterMadeAtMs)
        {
            await store.Delete(video.PosterKeyAt(old), cancellationToken);
        }
    }

    /// <summary>Stores every size of the video, and returns the large one to take posters from.</summary>
    private async Task<byte[]> MakeSizes(MenuItemVideo video, byte[] original, CancellationToken cancellationToken)
    {
        var made = await ffmpeg.MakeSizes(original, MenuVideoSize.All, cancellationToken);
        foreach (var size in made)
        {
            await store.Put(video.KeyOf(size.Size), size.Content, cancellationToken);

            var file = video.Made(size.Size);
            (file.Width, file.Height, file.Bytes) = (size.Width, size.Height, size.Content.Length);
        }

        return made.Single(m => m.Size == MenuVideoSize.Large).Content;
    }

    private async Task MakePoster(MenuItemVideo video, byte[] large, CancellationToken cancellationToken)
    {
        var at = video.PosterAtMs;
        var frame = await ffmpeg.Frame(large, at / 1000.0, cancellationToken);
        await store.Put(video.PosterKeyAt(at), Images.AsWebp(frame, PosterQuality), cancellationToken);
        video.PosterMadeAtMs = at;
    }

    /// <summary>
    /// Removes a video that can never be shown, so it neither waits for ever in the editor nor holds up the others;
    /// then, once that is committed, its files.
    /// </summary>
    private async Task Discard(KhaidaiDb db, MenuItemVideo video, CancellationToken cancellationToken)
    {
        db.MenuItemVideos.Remove(video);
        await db.SaveChangesAsync(cancellationToken);
        await db.Database.CommitTransactionAsync(cancellationToken);

        foreach (var key in video.Keys)
        {
            await store.Delete(key, cancellationToken);
        }
    }

    private async Task<byte[]?> Read(string key, CancellationToken cancellationToken)
    {
        await using var stored = await store.Open(key, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await stored.CopyToAsync(buffer, cancellationToken);

        return buffer.ToArray();
    }
}
