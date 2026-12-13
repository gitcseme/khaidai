using System.Diagnostics;
using Khaidai.Core;
using Khaidai.Core.Billing;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Planning;
using Microsoft.AspNetCore.SignalR;

namespace Khaidai.Api.Modules;

/// <summary>
/// The one place that knows which screens hear of what happened: it pushes a "something changed" hint to each of
/// their <see cref="LiveHub"/> groups, and the screens reload the state themselves. Core services tell it once their
/// work is saved, never for something refused.
/// </summary>
public sealed class LiveHints(IHubContext<LiveHub> hub) : IHappenings
{
    public sealed record Hint(string Topic);

    public async Task Tell(Happening happening)
    {
        switch (happening)
        {
            case RoundArrived(var restaurantId, var visit):
                await RoundShown(restaurantId, visit);
                break;
            case RoundChanged(var restaurantId, var visit):
                await RoundShown(restaurantId, visit);
                break;
            case CartPublished(var visit):
                await Table(visit);
                break;
            case TableMessageSent(var visit):
                await Table(visit);
                break;
            case PhoneRemoved(var visit):
                await Table(visit);
                break;

            // The visit's phones reload to find their Order at its new Table; the screens that light Tables up too,
            // should it have asked for the Bill.
            case OrderMoved(var restaurantId, var visit):
                await RoundShown(restaurantId, visit);
                await BillRequests(restaurantId);
                break;

            // Its Rounds leave the Kitchen, the Table goes dark on Staff screens, and the visit's phones reload, to
            // find they are no longer linked to the Table and keep the paid Bill.
            case OrderClosed(var restaurantId, var closedVisit):
                await RoundShown(restaurantId, closedVisit);
                await BillRequests(restaurantId);
                break;

            // The Tables screens that light Tables up reload, to tell Guests the new code.
            case TableCodeChanged(var restaurantId):
                await Send(LiveHub.BillRequestsGroup(restaurantId), "staff.tables");
                break;

            // Waiter, Cashier and Manager screens light the Table up; Manager screens raise a call nobody answered.
            case WaiterCallChanged(var restaurantId, var visit):
                await Table(visit);
                await Send(LiveHub.BillRequestsGroup(restaurantId), "staff.waiter-calls");
                await Alerts(restaurantId);
                break;
            case BillAsked(var restaurantId, var visit):
                await Table(visit);
                await BillRequests(restaurantId);
                break;

            // Staff screens on Tables' Orders reload what is still owed.
            case PaymentTaken(var restaurantId):
                await TableOrders(restaurantId);
                break;
            case BillCorrected(var restaurantId, var openVisit):
                await TableOrders(restaurantId);
                if (openVisit is not null)
                {
                    await Table(openVisit);
                }

                break;
            case SoldOutMarked(var restaurantId):
                await Send(LiveHub.KitchenGroup(restaurantId), "kitchen.sold-out");
                break;
            case AlertsRaised(var restaurantId):
                await Alerts(restaurantId);
                break;

            // Everyone on the Plan's screen reloads it; the phone that changed it has it already.
            case PlanChanged(var planId):
                await Send(LiveHub.PlanGroup(planId), "plan.picks");
                break;
            default:
                throw new UnreachableException($"No screen hears of {happening}.");
        }
    }

    /// <summary>
    /// A Round arrived or changed: every Kitchen screen of the Restaurant, every Staff screen on a Table's Order and
    /// every phone at its Table reload, and so do Manager screens, which raise a Round only while it waits.
    /// </summary>
    private async Task RoundShown(Guid restaurantId, TableVisit visit)
    {
        await Send(LiveHub.KitchenGroup(restaurantId), "kitchen.rounds");
        await TableOrders(restaurantId);
        await Table(visit);
        await Alerts(restaurantId);
    }

    /// <summary>The Staff screens of the Restaurant showing a Table's Order.</summary>
    private Task TableOrders(Guid restaurantId) =>
        Send(LiveHub.TableOrdersGroup(restaurantId), "staff.table-orders");

    /// <summary>The Waiter, Cashier and Manager screens that light up Tables asking for the Bill.</summary>
    private Task BillRequests(Guid restaurantId) =>
        Send(LiveHub.BillRequestsGroup(restaurantId), "staff.bill-requests");

    /// <summary>The Manager screens, which raise late Rounds, late Waiter Calls and Idle Orders.</summary>
    private Task Alerts(Guid restaurantId) => Send(LiveHub.AlertsGroup(restaurantId), "manager.alerts");

    /// <summary>The phones of the Table's visit, which share its Order: Carts, Rounds, the Bill and messages.</summary>
    private Task Table(TableVisit visit) => Send(LiveHub.TableGroup(visit), "table.order");

    private Task Send(string group, string topic) => hub.Clients.Group(group).SendAsync("changed", new Hint(topic));
}
