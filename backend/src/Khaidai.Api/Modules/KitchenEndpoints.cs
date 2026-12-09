using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Kitchen queue and the Kitchen's work on each Round: Accept with an ETA, change it, Ready, undo the last step,
/// and Void a whole Round before Accepting it. Every change tells the Kitchen screens and the Round's Table.
/// </summary>
public static class KitchenEndpoints
{
    /// <param name="By">Who sent it: the Guest's display name, or the Staff member's name.</param>
    /// <param name="ByStaff">Whether a Staff member sent it for the Guests.</param>
    /// <param name="Status">"WaitingForKitchen", "Cooking", "Ready" or "Voided".</param>
    /// <param name="EtaMinutes">While Cooking, the ETA last given.</param>
    /// <param name="ReadyInSeconds">While Cooking, how long until the ETA runs out; below 0 when late.</param>
    /// <param name="Undo">What the Staff member looking may undo now; null when nothing.</param>
    /// <param name="VoidReason">When Voided, why: one of the fixed reasons.</param>
    public sealed record KitchenRoundDto(
        Guid Id,
        Guid OrderId,
        string Table,
        string By,
        bool ByStaff,
        DateTimeOffset SentAt,
        string Status,
        int? EtaMinutes,
        int? ReadyInSeconds,
        KitchenUndoDto? Undo,
        string? VoidReason,
        IReadOnlyList<KitchenLineDto> Lines);

    /// <param name="Step">"Accepted", "EtaChanged" or "Ready".</param>
    /// <param name="SecondsLeft">How long the undo stays open; null for a Manager, who may undo at any time.</param>
    public sealed record KitchenUndoDto(string Step, int? SecondsLeft);

    /// <param name="Options">The picked Options' names, in Menu order, as they were when the Round arrived.</param>
    /// <param name="VoidReason">When Staff Voided the item, why; null while it stands.</param>
    public sealed record KitchenLineDto(
        Guid Id,
        string Name,
        int Quantity,
        long UnitPricePoisha,
        IReadOnlyList<string> Options,
        string? Note,
        string? VoidReason);

    public sealed record EtaRequest(int EtaMinutes);

    /// <param name="Reason">"SoldOut", "GuestChangedMind", "WrongItem", "MistakenOrPrank" or "Other".</param>
    public sealed record VoidRequest(string? Reason);

    public static void MapKitchen(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var rounds = app.MapStaffGroup("/api/kitchen/rounds").RequirePermission(StaffPermission.Kitchen);

        rounds.MapGet("", async (ClaimsPrincipal user, KitchenQueue queue) =>
            Results.Ok((await queue.Rounds(HandOf(user))).Select(ToDto)));

        rounds.MapPost(
            "/{id:guid}/accept",
            (Guid id, EtaRequest request, ClaimsPrincipal user, RoundProgress progress, KhaidaiDb db, LiveHints hints) =>
                Told(progress.Accept(HandOf(user), id, request.EtaMinutes), db, hints));

        rounds.MapPost(
            "/{id:guid}/eta",
            (Guid id, EtaRequest request, ClaimsPrincipal user, RoundProgress progress, KhaidaiDb db, LiveHints hints) =>
                Told(progress.ChangeEta(HandOf(user), id, request.EtaMinutes), db, hints));

        rounds.MapPost(
            "/{id:guid}/ready",
            (Guid id, ClaimsPrincipal user, RoundProgress progress, KhaidaiDb db, LiveHints hints) =>
                Told(progress.MarkReady(HandOf(user), id), db, hints));

        rounds.MapPost(
            "/{id:guid}/undo",
            (Guid id, ClaimsPrincipal user, RoundProgress progress, KhaidaiDb db, LiveHints hints) =>
                Told(progress.Undo(HandOf(user), id), db, hints));

        // A Void is a sensitive action: the PIN again, on this device, in the last couple of minutes.
        rounds.MapPost(
                "/{id:guid}/void",
                (Guid id, VoidRequest request, ClaimsPrincipal user, RoundProgress progress, KhaidaiDb db, LiveHints hints) =>
                    VoidReasons.Parse(request.Reason).Answer(
                        reason => Notified(progress.Void(HandOf(user), id, reason), db, hints),
                        _ => Results.NoContent()))
            .RequireStepUp();
    }

    /// <summary>The signed-in Staff member, working the Kitchen queue.</summary>
    private static KitchenHand HandOf(ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Name)!,
        StaffPermissions.Of(user.HeldStaffRoles()).Contains(StaffPermission.ChangeRoundsLater));

    private static async Task<IResult> Told(Task<Outcome<TableVisit>> change, KhaidaiDb db, LiveHints hints) =>
        (await Notified(change, db, hints)).Answer(_ => Results.NoContent());

    /// <summary>Once a Round changed, everyone who shows it is told (<see cref="LiveHints.RoundChanged"/>).</summary>
    internal static async Task<Outcome<TableVisit>> Notified(
        Task<Outcome<TableVisit>> change,
        KhaidaiDb db,
        LiveHints hints)
    {
        var outcome = await change;
        if (outcome is Outcome<TableVisit>.Done { Value: var visit })
        {
            await hints.RoundChanged(db.RestaurantId, visit);
        }

        return outcome;
    }

    /// <summary>A Round's lines as Staff read them, the same on the Kitchen screen and a Table's Order.</summary>
    internal static IReadOnlyList<KitchenLineDto> ToDto(IEnumerable<QueuedLine> lines) =>
        lines
            .Select(l => new KitchenLineDto(
                l.Id,
                l.Name,
                l.Quantity,
                l.UnitPricePoisha,
                l.Options,
                l.Note,
                l.VoidReason?.ToString()))
            .ToList();

    private static KitchenRoundDto ToDto(QueuedRound round) => new(
        round.Id,
        round.OrderId,
        round.Table,
        round.By,
        round.ByStaff,
        round.SentAt,
        round.Status.ToString(),
        round.EtaMinutes,
        round.ReadyInSeconds,
        round.Undo is { } undo ? new KitchenUndoDto(undo.Step.ToString(), undo.SecondsLeft) : null,
        round.VoidReason?.ToString(),
        ToDto(round.Lines));
}
