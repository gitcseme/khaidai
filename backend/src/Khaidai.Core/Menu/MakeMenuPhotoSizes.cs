using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// Makes the sizes of every newly uploaded Menu photo (<see cref="MenuPhotoSize.All"/>), Restaurant by Restaurant;
/// Guests see a photo once they are made.
/// </summary>
public sealed class MakeMenuPhotoSizes(
    IDbContextFactory<KhaidaiDb> units,
    IMediaStore store,
    TimeProvider clock,
    ILogger<MakeMenuPhotoSizes> logger)
    : IScheduledJob
{
    public string Name => "make-menu-photo-sizes";

    // As often as the worker checks for due jobs, so a Manager waits seconds, not minutes, to see their photo.
    public string Cron => "*/5 * * * * *";

    public Task Run(CancellationToken cancellationToken) =>
        RestaurantSweeps.ForEach(
            units,
            $"SELECT khaidai_restaurants_with_unready_menu_photos() AS \"Value\"",
            db => Make(db, cancellationToken),
            logger,
            cancellationToken);

    /// <summary>Each photo is saved on its own, so one removed meanwhile holds up none of the others.</summary>
    private async Task Make(KhaidaiDb db, CancellationToken cancellationToken)
    {
        var photos = await db.MenuItemPhotos.Where(p => p.SizesMadeAt == null).ToListAsync(cancellationToken);

        foreach (var photo in photos)
        {
            if (await Original(photo, cancellationToken) is not { } original)
            {
                logger.LogError("Menu photo {PhotoId} lost its original, so it is removed.", photo.Id);
                await Discard(db, photo, cancellationToken);
                continue;
            }

            try
            {
                foreach (var size in MenuPhotoSize.All)
                {
                    var resized = Images.CoverAsWebp(original, size.Width, size.Height, size.Quality);
                    await store.Put(photo.KeyOf(size), resized, cancellationToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Menu photo {PhotoId} couldn't be resized, so it is removed.", photo.Id);
                await Discard(db, photo, cancellationToken);
                continue;
            }

            photo.SizesMadeAt = clock.GetUtcNow();
            if (!await SaveUnlessRemoved(db, photo, cancellationToken))
            {
                // A Manager removed it while its sizes were being made: they go too.
                foreach (var key in photo.Keys)
                {
                    await store.Delete(key, cancellationToken);
                }
            }
        }
    }

    /// <summary>
    /// Removes a photo that can never be shown, with whatever files it has, so it neither waits for ever in the
    /// editor nor holds up the Restaurant's other photos.
    /// </summary>
    private async Task Discard(KhaidaiDb db, MenuItemPhoto photo, CancellationToken cancellationToken)
    {
        db.MenuItemPhotos.Remove(photo);
        await SaveUnlessRemoved(db, photo, cancellationToken);

        foreach (var key in photo.Keys)
        {
            await store.Delete(key, cancellationToken);
        }
    }

    private async Task<byte[]?> Original(MenuItemPhoto photo, CancellationToken cancellationToken)
    {
        await using var stored = await store.Open(photo.OriginalKey, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await stored.CopyToAsync(buffer, cancellationToken);

        return buffer.ToArray();
    }

    /// <summary>Saves the photo's change; false when it was removed meanwhile, so there was nothing to save.</summary>
    private static async Task<bool> SaveUnlessRemoved(KhaidaiDb db, MenuItemPhoto photo, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(photo).State = EntityState.Detached;

            return false;
        }
    }
}
