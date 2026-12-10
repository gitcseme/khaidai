using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The awkward cases at a Table: a Manager Clears it or gives it a new Table Code; a Cashier or Manager moves its
/// Order to a free Table or removes a stranger's phone. The sensitive ones ask for the PIN again.
/// </summary>
public static class TableActionEndpoints
{
    /// <param name="Reason">Why, in the Staff member's words.</param>
    public sealed record ReasonRequest(string? Reason);

    public static void MapTableActions(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var tables = app.MapStaffGroup("/api/staff/tables/{tableId:guid}");

        tables.MapPost("/clear", ClearTable)
            .RequirePermission(StaffPermission.RunTheRestaurant)
            .RequireStepUp();

        tables.MapPost("/move", MoveOrder).RequirePermission(StaffPermission.PaymentsAndPhones);

        tables.MapGet("/phones", async (Guid tableId, TableActions actions) =>
                await actions.Phones(tableId).Answer(phones =>
                    Results.Ok(phones.Select(p => new JoinedPhoneDto(p.Id, p.Name, p.JoinedAt)))))
            .RequirePermission(StaffPermission.PaymentsAndPhones);

        tables.MapPost("/phones/{phoneId:guid}/remove", RemovePhone)
            .RequirePermission(StaffPermission.PaymentsAndPhones)
            .RequireStepUp();

        tables.MapPost("/new-code", NewTableCode)
            .RequirePermission(StaffPermission.RunTheRestaurant);
    }

    /// <param name="ToTableId">A free Table: no open Order, and no Guests joined to it.</param>
    public sealed record MoveRequest(Guid ToTableId);

    /// <summary>
    /// A move tells what a Round tells, the Kitchen, the Staff screens and the visit's phones, which reload to find
    /// their Order at its new Table; and the screens that light Tables up, should it have asked for the Bill.
    /// </summary>
    private static async Task<IResult> MoveOrder(
        Guid tableId,
        MoveRequest request,
        TableActions actions,
        LiveHints hints)
    {
        var outcome = await actions.Move(tableId, request.ToTableId);

        if (outcome is Outcome<OrderMoved>.Done { Value: var moved })
        {
            await hints.RoundChanged(moved.RestaurantId, moved.Visit);
            await hints.BillRequestsChanged(moved.RestaurantId);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    /// <summary>A new Table Code tells the Tables screens, which show it to Staff to tell the Guests.</summary>
    private static async Task<IResult> NewTableCode(
        Guid tableId,
        ClaimsPrincipal user,
        TableActions actions,
        LiveHints hints,
        IConfiguration config)
    {
        var outcome = await actions.NewCode(tableId);

        if (outcome is Outcome<Table>.Done)
        {
            await hints.TableCodesChanged(user.StaffRestaurantId());
        }

        return outcome.Answer(t => Results.Ok(TableEndpoints.ToDto(t, config)));
    }

    /// <summary>A phone joined to a Table's visit, by the display name its Guest picked.</summary>
    public sealed record JoinedPhoneDto(Guid Id, string Name, DateTimeOffset JoinedAt);

    /// <summary>The removed phone, like every other at the Table, reloads, and finds it is no longer linked.</summary>
    private static async Task<IResult> RemovePhone(
        Guid tableId,
        Guid phoneId,
        ReasonRequest request,
        ClaimsPrincipal user,
        TableActions actions,
        LiveHints hints)
    {
        var outcome = await actions.RemovePhone(tableId, phoneId, request.Reason, user.StaffHand());

        if (outcome is Outcome<TableVisit>.Done { Value: var visit })
        {
            await hints.TableChanged(visit);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    /// <summary>
    /// Clear Table tells what paying a Bill tells: the Kitchen, the Staff screens and the visit's phones.
    /// </summary>
    private static async Task<IResult> ClearTable(
        Guid tableId,
        ReasonRequest request,
        ClaimsPrincipal user,
        TableActions actions,
        LiveHints hints)
    {
        var outcome = await actions.Clear(tableId, request.Reason, user.StaffHand());

        if (outcome is Outcome<TableCleared>.Done { Value: var cleared })
        {
            await hints.OrderClosed(cleared.RestaurantId, cleared.ClosedVisit);
        }

        return outcome.Answer(_ => Results.NoContent());
    }
}
