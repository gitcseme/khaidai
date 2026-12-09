using Khaidai.Core.Ordering;
using Microsoft.AspNetCore.SignalR;

namespace Khaidai.Api.Modules;

/// <summary>Pushes "something changed" hints; screens reload the state themselves.</summary>
public sealed class LiveHints(IHubContext<LiveHub> hub)
{
    public sealed record Hint(string Topic);

    public Task KitchenRoundsChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.KitchenGroup(restaurantId))
            .SendAsync("changed", new Hint("kitchen.rounds"));

    /// <summary>A Menu Item was marked Sold Out or put back on sale.</summary>
    public Task KitchenSoldOutChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.KitchenGroup(restaurantId))
            .SendAsync("changed", new Hint("kitchen.sold-out"));

    /// <summary>Something Manager screens raise changed: a late Round, or an Idle Order.</summary>
    public Task AlertsChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.AlertsGroup(restaurantId))
            .SendAsync("changed", new Hint("manager.alerts"));

    /// <summary>Something in the Order a Table's phones share changed: a Cart, or a new Round.</summary>
    public Task TableChanged(TableVisit visit) =>
        hub.Clients
            .Group(LiveHub.TableGroup(visit))
            .SendAsync("changed", new Hint("table.order"));
}
