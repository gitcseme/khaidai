using Khaidai.Core.Staff;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Khaidai.Api.Modules;

/// <summary>
/// Live updates follow "push a hint, reload the state": the hub only tells a screen that something
/// changed, and the screen reloads over HTTP. Screens reload on every (re)connect too.
/// </summary>
public sealed class LiveHub : Hub
{
    public static string KitchenGroup(Guid restaurantId) => $"kitchen:{restaurantId}";

    /// <summary>Joins the Kitchen hints of the signed-in Staff member's own Restaurant.</summary>
    [Authorize(Policy = nameof(StaffPermission.Kitchen))]
    public Task WatchKitchen() =>
        Groups.AddToGroupAsync(Context.ConnectionId, KitchenGroup(Context.User!.StaffRestaurantId()));
}
