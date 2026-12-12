using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// The photos of Menu Items, in the Menu editor: a Manager, or Khaidai Admin on the Restaurant's behalf, adds them
/// from a phone's camera or gallery, removes them, and orders them. The browser crops and compresses a photo before
/// it is sent; the worker then makes its sizes (<see cref="MakeMenuPhotoSizes"/>). Each change is recorded in the
/// Menu edit history. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class MenuPhotos(KhaidaiDb db, IMediaStore store, TimeProvider clock, ILogger<MenuPhotos> logger)
{
    /// <summary>The largest upload: far above what the browser sends after compressing, far below a raw photo.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>The most pixels a photo may have: more than any phone camera takes, and safe to decode.</summary>
    public const long MaxPixels = 50_000_000;

    private static readonly MenuPhotoSize Largest = MenuPhotoSize.Large;

    private static readonly Refusal Unreadable =
        Refusal.Invalid("That file isn't a photo Khaidai can read. Use a JPEG, PNG or WebP image.");

    /// <summary>
    /// Adds a photo after the Menu Item's others, if it is an image big enough for every size, and the Menu Item has
    /// fewer photos than the Restaurant may give one.
    /// </summary>
    public async Task<Outcome<MenuItemPhoto>> Add(Editor editor, Guid itemId, byte[] content, string? contentType)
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

        if (size.Width < Largest.Width || size.Height < Largest.Height)
        {
            return Refusal.Invalid($"A photo is at least {Largest.Width} × {Largest.Height} pixels, so it stays sharp.");
        }

        if (!Images.Decodes(content))
        {
            return Unreadable;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Locked, so two uploads at once can't both take the last free place.
        if (await db.MenuItems.LockSingleOrDefault(m => m.Id, itemId) is not { } item)
        {
            return Refusal.NotFound();
        }

        var restaurantId = db.RestaurantId;
        var maxPhotos = await db.Restaurants
            .Where(r => r.Id == restaurantId)
            .Select(r => r.MaxPhotosPerMenuItem)
            .SingleAsync();
        var positions = await db.MenuItemPhotos.Where(p => p.MenuItemId == itemId).Select(p => p.Position).ToListAsync();
        if (positions.Count >= maxPhotos)
        {
            return Refusal.Conflict(maxPhotos == 0
                ? "This Restaurant can't add photos to its Menu Items. Khaidai can change that."
                : $"A Menu Item has at most {maxPhotos} photos at this Restaurant. Remove one first.");
        }

        var id = Guid.CreateVersion7();
        var photo = new MenuItemPhoto
        {
            Id = id,
            RestaurantId = restaurantId,
            MenuItemId = itemId,
            Position = positions.Count == 0 ? 0 : positions.Max() + 1,
            OriginalKey = $"{MenuItemPhoto.Folder(restaurantId, id)}/original{extension}",
            AddedAt = clock.GetUtcNow(),
        };

        await store.Put(photo.OriginalKey, content);
        try
        {
            db.MenuItemPhotos.Add(photo);
            await Save(editor, $"Added a photo to {item.Name.Display}");
            await transaction.CommitAsync();
        }
        catch
        {
            await DeleteFiles(photo);
            throw;
        }

        return photo;
    }

    /// <summary>Removes a photo of the Menu Item, its sizes too; the next one becomes the thumbnail.</summary>
    public async Task<Outcome<Saved>> Remove(Editor editor, Guid itemId, Guid photoId)
    {
        var item = await db.MenuItems.SingleOrDefaultAsync(m => m.Id == itemId);
        var photo = await db.MenuItemPhotos.SingleOrDefaultAsync(p => p.Id == photoId && p.MenuItemId == itemId);
        if (item is null || photo is null)
        {
            return Refusal.NotFound();
        }

        db.MenuItemPhotos.Remove(photo);
        await Save(editor, $"Removed a photo from {item.Name.Display}");
        await DeleteFiles(photo);

        return Saved.Now;
    }

    /// <summary>
    /// Deletes a photo's files once nothing points at them. Best effort: the photo is gone either way, and a file
    /// left behind is only storage, so a failure is logged rather than failing the request.
    /// </summary>
    private async Task DeleteFiles(MenuItemPhoto photo)
    {
        foreach (var key in photo.Keys)
        {
            try
            {
                await store.Delete(key);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Couldn't delete {Key} of removed Menu photo {PhotoId}.", key, photo.Id);
            }
        }
    }

    /// <summary>Puts the Menu Item's photos in this order, which lists each of them once; the first is the thumbnail.</summary>
    public async Task<Outcome<Saved>> Order(Editor editor, Guid itemId, IReadOnlyList<Guid> ids)
    {
        if (await db.MenuItems.SingleOrDefaultAsync(m => m.Id == itemId) is not { } item)
        {
            return Refusal.NotFound();
        }

        var photos = await db.MenuItemPhotos.Where(p => p.MenuItemId == itemId).ToListAsync();
        if (ids.Distinct().Count() != ids.Count || !ids.ToHashSet().SetEquals(photos.Select(p => p.Id)))
        {
            return Refusal.Invalid("The new order has to list every photo of the Menu Item once. Reload and try again.");
        }

        foreach (var photo in photos)
        {
            photo.Position = ids.ToList().IndexOf(photo.Id);
        }

        await Save(editor, $"Reordered the photos of {item.Name.Display}");

        return Saved.Now;
    }

    private async Task Save(Editor editor, string what)
    {
        db.MenuEdits.Add(MenuEdit.By(editor, db.RestaurantId, clock.GetUtcNow(), what));

        await db.SaveChangesAsync();
    }
}
