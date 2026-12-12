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

    /// <summary>
    /// A Round arrived or changed: every Kitchen screen of the Restaurant, every Staff screen on a Table's Order and
    /// every phone at its Table reload, and so do Manager screens, which raise a Round only while it waits.
    /// </summary>
    public async Task RoundChanged(Guid restaurantId, TableVisit visit)
    {
        await KitchenRoundsChanged(restaurantId);
        await hub.Clients
            .Group(LiveHub.TableOrdersGroup(restaurantId))
            .SendAsync("changed", new Hint("staff.table-orders"));
        await TableChanged(visit);
        await AlertsChanged(restaurantId);
    }

    /// <summary>
    /// A Payment was taken toward a Table's Bill: Staff screens on Tables' Orders reload what is still owed.
    /// </summary>
    public Task PaymentsChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.TableOrdersGroup(restaurantId))
            .SendAsync("changed", new Hint("staff.table-orders"));

    /// <summary>
    /// A Bill was paid and its Order closed: its Rounds leave the Kitchen, the Table goes dark on Staff screens, and
    /// the visit's phones reload, to find they are no longer linked to the Table and keep the paid Bill.
    /// </summary>
    public async Task OrderClosed(Guid restaurantId, TableVisit visit)
    {
        await RoundChanged(restaurantId, visit);
        await BillRequestsChanged(restaurantId);
    }

    /// <summary>A Table asked for the Bill: Waiter, Cashier and Manager screens light it up.</summary>
    public Task BillRequestsChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.BillRequestsGroup(restaurantId))
            .SendAsync("changed", new Hint("staff.bill-requests"));

    /// <summary>
    /// A Waiter Call rang, was answered or was cancelled: the Waiter, Cashier and Manager screens that light Tables up
    /// reload, and so do Manager screens, which raise a call nobody answered in time.
    /// </summary>
    public async Task WaiterCallsChanged(Guid restaurantId)
    {
        await hub.Clients
            .Group(LiveHub.BillRequestsGroup(restaurantId))
            .SendAsync("changed", new Hint("staff.waiter-calls"));
        await AlertsChanged(restaurantId);
    }

    /// <summary>
    /// A Table's code changed mid-visit: the Tables screens that light Tables up reload, to tell Guests the new one.
    /// </summary>
    public Task TableCodesChanged(Guid restaurantId) =>
        hub.Clients
            .Group(LiveHub.BillRequestsGroup(restaurantId))
            .SendAsync("changed", new Hint("staff.tables"));

    /// <summary>Something in the Order a Table's phones share changed: a Cart, a new Round, or a Bill request.</summary>
    public Task TableChanged(TableVisit visit) =>
        hub.Clients
            .Group(LiveHub.TableGroup(visit))
            .SendAsync("changed", new Hint("table.order"));

    /// <summary>Someone joined a Plan or changed their picks: every phone on its screen reloads it.</summary>
    public Task PlanChanged(Guid planId) =>
        hub.Clients
            .Group(LiveHub.PlanGroup(planId))
            .SendAsync("changed", new Hint("plan.picks"));
}
