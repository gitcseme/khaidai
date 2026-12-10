using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
using static Khaidai.Api.Modules.KitchenEndpoints;
using static Khaidai.Api.Modules.OrderingEndpoints;

namespace Khaidai.Api.Modules;

/// <summary>
/// Staff on the floor: a Table's open Order, Rounds sent for Guests without a phone, and Voiding items until the
/// Bill is paid. Every change tells the Kitchen screens and the Round's Table.
/// </summary>
public static class OrderCorrectionEndpoints
{
    /// <param name="Key">The Table's key, whose Menu (at /api/tables/{key}/menu) Staff order from.</param>
    /// <param name="Rounds">Every Round of the Table's open Order, oldest first; none when no Order is open.</param>
    /// <param name="OrderId">The Table's open Order; null when none is open.</param>
    /// <param name="LastPaidBill">The Table's latest paid Bill, which a Manager may reopen; null before one.</param>
    /// <param name="ReopenedBills">The Table's reopened Bills, waiting to be settled again.</param>
    public sealed record StaffTableOrderDto(
        Guid TableId,
        string Table,
        string Key,
        IReadOnlyList<StaffRoundDto> Rounds,
        Guid? OrderId,
        TableBillRefDto? LastPaidBill,
        IReadOnlyList<TableBillRefDto> ReopenedBills);

    /// <summary>A Bill a Table's visit paid, by its number.</summary>
    public sealed record TableBillRefDto(Guid OrderId, int Number);

    /// <param name="By">The Guest who sent it, or the Staff member who sent it for the Guests.</param>
    /// <param name="Status">"WaitingForKitchen", "Cooking", "Ready" or "Voided".</param>
    public sealed record StaffRoundDto(
        Guid Id,
        string By,
        bool ByStaff,
        DateTimeOffset SentAt,
        string Status,
        IReadOnlyList<KitchenLineDto> Lines);

    public static void MapOrderCorrections(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var tables = app.MapStaffGroup("/api/staff/tables/{tableId:guid}")
            .RequirePermission(StaffPermission.SubmitRoundsForGuests);

        tables.MapGet("/order", async (Guid tableId, TableOrder order) =>
            await order.ForStaff(tableId).Answer(view => Results.Ok(ToDto(view))));

        tables.MapPost("/rounds", SendRoundForGuests);

        var rounds = app.MapStaffGroup("/api/staff/rounds");

        // A Void is a sensitive action: the PIN again, on this device, in the last couple of minutes.
        rounds.MapPost("/{roundId:guid}/lines/{lineId:guid}/void", VoidItem)
            .RequirePermission(StaffPermission.VoidItems)
            .RequireStepUp();
    }

    private static Task<IResult> VoidItem(
        Guid roundId,
        Guid lineId,
        VoidRequest request,
        ClaimsPrincipal user,
        RoundProgress progress,
        KhaidaiDb db,
        LiveHints hints) =>
        VoidReasons.Parse(request.Reason).Answer(
            reason => Notified(progress.VoidItem(user.StaffHand(), roundId, lineId, reason), db, hints),
            _ => Results.NoContent());

    private static async Task<IResult> SendRoundForGuests(
        Guid tableId,
        RoundRequest request,
        ClaimsPrincipal user,
        RoundSender sender,
        LiveHints hints)
    {
        var outcome = await sender.SendForGuests(tableId, request.Id, user.StaffHand(), ToLines(request.Lines));

        return await Sent(outcome, hints);
    }

    private static StaffTableOrderDto ToDto(StaffTableView view) => new(
        view.Table.Id,
        view.Table.Label,
        view.Table.Key,
        view.Rounds
            .Select(r => new StaffRoundDto(
                r.Id,
                r.SenderName,
                r.ByStaff,
                r.SentAt,
                r.Status.ToString(),
                KitchenEndpoints.ToDto(QueuedLine.Of(r))))
            .ToList(),
        view.OrderId,
        view.LastPaidBill is { } last ? new TableBillRefDto(last.OrderId, last.Number) : null,
        view.ReopenedBills.Select(b => new TableBillRefDto(b.OrderId, b.Number)).ToList());
}
