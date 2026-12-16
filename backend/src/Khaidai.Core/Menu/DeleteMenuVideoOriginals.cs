using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khaidai.Core.Menu;

/// <summary>
/// Deletes the original upload of every Menu video whose sizes and first poster are made: nothing reads it any more,
/// and it can be many times the size of what Guests play. It runs every minute.
/// </summary>
/// <remarks>
/// A job of its own, rather than the last step of <see cref="MakeMenuVideos"/>, so it only ever sees videos whose
/// sizes are committed, and tries again after a failure. The file goes first and the row forgets it after, so a run
/// that stops between the two leaves a key the next run clears, never a file nobody knows of.
/// </remarks>
public sealed class DeleteMenuVideoOriginals(
    IDbContextFactory<KhaidaiDb> units,
    IMediaStore store,
    ILogger<DeleteMenuVideoOriginals> logger)
    : IScheduledJob
{
    public string Name => "delete-menu-video-originals";

    public string Cron => "0 * * * * *";

    public Task Run(CancellationToken cancellationToken) =>
        RestaurantSweeps.ForEach(
            units,
            $"SELECT khaidai_restaurants_with_spent_menu_video_originals() AS \"Value\"",
            db => Delete(db, cancellationToken),
            logger,
            cancellationToken);

    private async Task Delete(KhaidaiDb db, CancellationToken cancellationToken)
    {
        var spent = await db.MenuItemVideos
            .Where(v => v.SizesMadeAt != null && v.OriginalKey != null)
            .Select(v => new { v.Id, Key = v.OriginalKey! })
            .ToListAsync(cancellationToken);

        var deleted = new List<Guid>();
        foreach (var original in spent)
        {
            try
            {
                await store.Delete(original.Key, cancellationToken);
                deleted.Add(original.Id);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                // Guests play the sizes, so they notice nothing; the Restaurant's other originals still go.
                logger.LogWarning(
                    e,
                    "Couldn't delete the original of Menu video {VideoId}; the next run tries again.",
                    original.Id);
            }
        }

        // All at once and last, so no row is locked, holding up its Manager, while files are deleted. It changes only
        // this column, and passes over a video a Manager removed meanwhile.
        await db.MenuItemVideos
            .Where(v => deleted.Contains(v.Id))
            .ExecuteUpdateAsync(v => v.SetProperty(x => x.OriginalKey, (string?)null), cancellationToken);
    }
}
