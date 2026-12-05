using Khaidai.Core.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Modules;

/// <summary>
/// Live updates follow "push a hint, reload the state": the hub only tells a screen that something
/// changed, and the screen reloads over HTTP. Screens reload on every (re)connect too.
/// </summary>
public sealed class LiveHub(KhaidaiDb db) : Hub
{
    public static string KitchenGroup(Guid restaurantId) => $"kitchen:{restaurantId}";

    // Open to anyone until Staff sign-in arrives (ticket #2).
    public async Task WatchKitchen(string restaurantSlug)
    {
        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Slug == restaurantSlug)
            ?? throw new HubException("No such Restaurant.");

        await Groups.AddToGroupAsync(Context.ConnectionId, KitchenGroup(restaurant.Id));
    }
}
