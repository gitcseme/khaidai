using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// Waiter Calls: "Call Waiter" on a phone at the Table, which every phone there follows, and "Going" on the Waiter,
/// Cashier and Manager screens that light the Table up.
/// </summary>
public static class WaiterCallEndpoints
{
    /// <summary>The Table's Waiter Call as every phone there sees it.</summary>
    /// <param name="Status">"None", "Called" or "Coming".</param>
    /// <param name="By">While Called, the display name of the Guest who called.</param>
    /// <param name="Mine">While Called, whether this phone called: only it may cancel.</param>
    /// <param name="CallAgainAt">While Coming, when a phone at the Table may call again.</param>
    public sealed record WaiterCallDto(string Status, string? By, bool Mine, DateTimeOffset? CallAgainAt);

    /// <summary>A Table's Waiter Call as the Staff screens that answer them see it.</summary>
    /// <param name="By">The display name of the Guest who called.</param>
    /// <param name="GoingBy">Once answered, the Staff member who tapped "Going"; null while it rings.</param>
    public sealed record StaffWaiterCallDto(
        Guid Id,
        Guid TableId,
        string Table,
        string By,
        DateTimeOffset CalledAt,
        string? GoingBy,
        DateTimeOffset? GoingAt);

    public static void MapWaiterCalls(this IEndpointRouteBuilder app)
    {
        var table = app.MapTableGroup();

        table.MapGet("/waiter-call", async (string tableKey, HttpContext http, WaiterCalls calls) =>
            await calls.AtTable(tableKey, http.DeviceToken())
                .Answer(c => Results.Ok(new WaiterCallDto(c.Status.ToString(), c.By, c.Mine, c.CallAgainAt))));

        table.MapPost("/waiter-call", async (string tableKey, HttpContext http, WaiterCalls calls, LiveHints hints) =>
            await HintAndAnswer(await calls.Call(tableKey, http.DeviceToken()), hints));

        table.MapDelete("/waiter-call", async (string tableKey, HttpContext http, WaiterCalls calls, LiveHints hints) =>
            await HintAndAnswer(await calls.Cancel(tableKey, http.DeviceToken()), hints));

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var staff = app.MapStaffGroup("/api/staff/waiter-calls").RequirePermission(StaffPermission.WaiterCalls);

        staff.MapGet("", async (WaiterCalls calls) => (await calls.Open()).Select(ToDto));

        staff.MapPost(
            "/{callId:guid}/going",
            async (Guid callId, ClaimsPrincipal user, WaiterCalls calls, LiveHints hints) =>
                await HintAndAnswer(await calls.Going(callId, user.StaffHand()), hints));
    }

    /// <summary>A change tells every phone at the Table and every Staff screen that lights Tables up.</summary>
    private static async Task<IResult> HintAndAnswer(Outcome<WaiterCallChanged> outcome, LiveHints hints)
    {
        if (outcome is Outcome<WaiterCallChanged>.Done { Value: { Changed: true } changed })
        {
            await hints.TableChanged(changed.Visit);
            await hints.WaiterCallsChanged(changed.RestaurantId);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    private static StaffWaiterCallDto ToDto(StaffWaiterCall c) =>
        new(c.Id, c.TableId, c.Table, c.By, c.CalledAt, c.GoingBy, c.GoingAt);
}
