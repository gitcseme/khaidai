using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// The one video of a Menu Item, in the Menu editor: a Manager, or Khaidai Admin on the Restaurant's behalf, adds it
/// from a phone's camera or gallery, picks the moment its poster shows, and removes it. The browser trims a video to
/// 15 seconds before it is sent; the worker then makes its sizes and poster (<see cref="MakeMenuVideos"/>). Each change
/// is recorded in the Menu edit history. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class MenuVideos(KhaidaiDb db, IMediaStore store, Ffmpeg ffmpeg, TimeProvider clock, ILogger<MenuVideos> logger)
{
    /// <summary>The largest upload: room for 15 seconds of a phone's full-quality video.</summary>
    public const int MaxBytes = 60 * 1024 * 1024;

    /// <summary>
    /// How far past <see cref="MenuItemVideo.MostSeconds"/> a trimmed video may run: the browser cuts without
    /// re-encoding, so the last audio frames and the container's rounding can add a few tenths of a second.
    /// </summary>
    private const double LengthLeewaySeconds = 1;

    /// <summary>Adds the Menu Item's video, if it is one of 15 seconds at most, and the Restaurant may have videos.</summary>
    public async Task<Outcome<MenuItemVideo>> Add(Editor editor, Guid itemId, byte[] content, string? contentType)
    {
        if (contentType is null || !contentType.StartsWith("video/") || MediaKeys.ExtensionOf(contentType) is not { } extension)
        {
            return Refusal.Invalid("A video is an MP4, MOV or WebM file.");
        }

        if (content.Length > MaxBytes)
        {
            return Refusal.Invalid($"A video is at most {MaxBytes / 1024 / 1024} MB.");
        }

        var restaurantId = db.RestaurantId;
        if (!await db.Restaurants.Where(r => r.Id == restaurantId).Select(r => r.VideoAllowed).SingleAsync())
        {
            return Refusal.Conflict("This Restaurant can't add videos to its Menu Items. Khaidai can change that.");
        }

        if (await ffmpeg.Probe(content) is not { } video)
        {
            return Refusal.Invalid("That file isn't a video Khaidai can read. Use an MP4, MOV or WebM video.");
        }

        if (video.Seconds > MenuItemVideo.MostSeconds + LengthLeewaySeconds)
        {
            return Refusal.Invalid($"A video is at most {MenuItemVideo.MostSeconds} seconds. Trim it first.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Locked, so two uploads at once can't both become the Menu Item's video.
        if (await db.MenuItems.LockSingleOrDefault(m => m.Id, itemId) is not { } item)
        {
            return Refusal.NotFound();
        }

        if (await db.MenuItemVideos.AnyAsync(v => v.MenuItemId == itemId))
        {
            return Refusal.Conflict("A Menu Item has one video. Remove it first.");
        }

        var id = Guid.CreateVersion7();
        var originalKey = $"{MenuItemVideo.Folder(restaurantId, id)}/original{extension}";
        var added = new MenuItemVideo
        {
            Id = id,
            RestaurantId = restaurantId,
            MenuItemId = itemId,
            OriginalKey = originalKey,
            Seconds = video.Seconds,
            AddedAt = clock.GetUtcNow(),
            PosterAtMs = FirstPosterAt(video.Seconds),
        };

        await store.Put(originalKey, content);
        try
        {
            db.MenuItemVideos.Add(added);
            await Save(editor, $"Added a video to {item.Name.Display}");
            await transaction.CommitAsync();
        }
        catch
        {
            await DeleteFiles(added);
            throw;
        }

        return added;
    }

    /// <summary>Shows the moment <paramref name="atSeconds"/> into the video as its poster, once the worker has made it.</summary>
    public async Task<Outcome<MenuItemVideo>> ChangePoster(Editor editor, Guid itemId, double atSeconds)
    {
        if (await Video(itemId) is not ({ } item, { } video))
        {
            return Refusal.NotFound();
        }

        if (!double.IsFinite(atSeconds) || atSeconds < 0 || atSeconds >= video.Seconds)
        {
            return Refusal.Invalid($"Pick a moment from 0 to {video.Seconds:0.#} seconds into the video.");
        }

        video.PosterAtMs = (int)Math.Round(atSeconds * 1000);
        await Save(editor, $"Changed the video poster of {item.Name.Display}");

        return video;
    }

    /// <summary>Removes the Menu Item's video, its sizes and poster too.</summary>
    public async Task<Outcome<Saved>> Remove(Editor editor, Guid itemId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Locked, so it waits for the worker making its sizes, and then deletes every file it made.
        if (await db.MenuItems.SingleOrDefaultAsync(m => m.Id == itemId) is not { } item
            || await db.MenuItemVideos.LockSingleOrDefault(v => v.MenuItemId, itemId) is not { } video)
        {
            return Refusal.NotFound();
        }

        db.MenuItemVideos.Remove(video);
        await Save(editor, $"Removed the video from {item.Name.Display}");
        await transaction.CommitAsync();
        await DeleteFiles(video);

        return Saved.Now;
    }

    /// <summary>A moment a second in, past the black of a fade-in, or the start of a shorter video.</summary>
    private static int FirstPosterAt(double seconds) => seconds > 2 ? 1000 : 0;

    private async Task<(MenuItem, MenuItemVideo)?> Video(Guid itemId)
    {
        var item = await db.MenuItems.SingleOrDefaultAsync(m => m.Id == itemId);
        var video = await db.MenuItemVideos.SingleOrDefaultAsync(v => v.MenuItemId == itemId);

        return item is null || video is null ? null : (item, video);
    }

    /// <summary>
    /// Deletes a video's files once nothing points at them. Best effort: the video is gone either way, and a file
    /// left behind is only storage, so a failure is logged rather than failing the request.
    /// </summary>
    private async Task DeleteFiles(MenuItemVideo video)
    {
        foreach (var key in video.Keys)
        {
            try
            {
                await store.Delete(key);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Couldn't delete {Key} of removed Menu video {VideoId}.", key, video.Id);
            }
        }
    }

    private async Task Save(Editor editor, string what)
    {
        db.MenuEdits.Add(MenuEdit.By(editor, db.RestaurantId, clock.GetUtcNow(), what));

        await db.SaveChangesAsync();
    }
}
