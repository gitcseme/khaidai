using Khaidai.Core;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Planning;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Khaidai.Api.Modules;

/// <summary>
/// Live updates follow "push a hint, reload the state": the hub only tells a screen that something
/// changed, and the screen reloads over HTTP. Screens reload on every (re)connect too.
/// </summary>
public sealed class LiveHub(KhaidaiDb db, TableJoining joining, TableSetup tables, Plans plans) : Hub
{
    public static string KitchenGroup(Guid restaurantId) => $"kitchen:{restaurantId}";

    /// <summary>The phones of one visit to a Table; a later visit, after the Order closes, is another group.</summary>
    public static string TableGroup(TableVisit visit) => $"table:{visit.VisitId}";

    /// <summary>Joins the Kitchen hints of the signed-in Staff member's own Restaurant.</summary>
    [Authorize(Policy = nameof(StaffPermission.Kitchen))]
    public Task WatchKitchen() =>
        Groups.AddToGroupAsync(Context.ConnectionId, KitchenGroup(Context.User!.StaffRestaurantId()));

    /// <summary>The Manager screens of one Restaurant, which raise late Rounds and Idle Orders.</summary>
    public static string AlertsGroup(Guid restaurantId) => $"alerts:{restaurantId}";

    /// <summary>Joins the alert hints of the signed-in Manager's or Owner's own Restaurant.</summary>
    [Authorize(Policy = nameof(StaffPermission.RunTheRestaurant))]
    public Task WatchAlerts() =>
        Groups.AddToGroupAsync(Context.ConnectionId, AlertsGroup(Context.User!.StaffRestaurantId()));

    /// <summary>The Staff screens of one Restaurant showing a Table's Order.</summary>
    public static string TableOrdersGroup(Guid restaurantId) => $"table-orders:{restaurantId}";

    /// <summary>Joins the hints that the Rounds of the signed-in Staff member's Restaurant changed.</summary>
    [Authorize(Policy = nameof(StaffPermission.SubmitRoundsForGuests))]
    public Task WatchTableOrders() =>
        Groups.AddToGroupAsync(Context.ConnectionId, TableOrdersGroup(Context.User!.StaffRestaurantId()));

    /// <summary>
    /// The Staff screens of one Restaurant that light up Tables asking for the Bill or calling a waiter; never the
    /// Kitchen's.
    /// </summary>
    public static string BillRequestsGroup(Guid restaurantId) => $"bill-requests:{restaurantId}";

    /// <summary>
    /// Joins the Bill-request and Waiter Call hints of the signed-in Waiter's, Cashier's or Manager's own Restaurant.
    /// </summary>
    [Authorize(Policy = nameof(StaffPermission.WaiterCalls))]
    public Task WatchBillRequests() =>
        Groups.AddToGroupAsync(Context.ConnectionId, BillRequestsGroup(Context.User!.StaffRestaurantId()));

    /// <summary>
    /// Joins the hints of the Table with this key, for its current visit: only a phone that entered the Table Code
    /// hears what its Table is picking and sending.
    /// </summary>
    public async Task WatchTable(string tableKey)
    {
        var token = Context.GetHttpContext() is { } http ? GuestDevice.KnownDeviceToken(http) : null;

        // The hub decides the Restaurant the way the Table route group does for HTTP (ADR 0002): by the key, and
        // never for a Table a Manager has deleted.
        if (token is null || !await db.ScopeToRestaurantOfTable(tableKey) || await tables.WhyGone(tableKey) is not null)
        {
            throw new HubException(TableJoining.NotJoined.Message);
        }

        if (await joining.Seat(tableKey, token) is not Outcome<SeatedPhone>.Done { Value: var seated })
        {
            throw new HubException(TableJoining.NotJoined.Message);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, TableGroup(seated.Visit));
    }

    /// <summary>The phones on one Plan's screen.</summary>
    public static string PlanGroup(Guid planId) => $"plan:{planId}";

    /// <summary>
    /// Joins the hints of the Plan with this key: anyone with its link sees it, so anyone with the link hears when it
    /// changes.
    /// </summary>
    public async Task WatchPlan(string planKey)
    {
        if (!await db.ScopeToRestaurantOfPlan(planKey) || await plans.Find(planKey) is not { } plan)
        {
            throw new HubException("There is no such Plan.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, PlanGroup(plan.Id));
    }
}
