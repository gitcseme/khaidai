using Khaidai.Core;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

public static class OrderingEndpoints
{
    /// <param name="OptionIds">The Options picked for this line; none when left out.</param>
    /// <param name="Note">The Guest's note for the Kitchen, up to 100 characters.</param>
    public sealed record LineRequest(Guid MenuItemId, int Quantity, IReadOnlyList<Guid>? OptionIds, string? Note);

    public sealed record RoundRequest(Guid Id, IReadOnlyList<LineRequest> Lines);

    public sealed record RoundSent(Guid RoundId, Guid OrderId);

    /// <param name="Name">The display name the Guest picked, so the others at the Table know which picks are theirs.</param>
    public sealed record TableCodeRequest(string Code, string? Name);

    /// <param name="Joined">Whether this phone entered the Table Code for the Table's current visit.</param>
    /// <param name="Name">The display name it joined with; null when it hasn't joined.</param>
    /// <param name="Removed">Staff removed this phone from the visit's Order: it can't rejoin it.</param>
    /// <param name="MovedTo">The key of the Table Staff moved this phone's Order to; null otherwise.</param>
    public sealed record JoinedDto(bool Joined, string? Name, bool Removed, string? MovedTo);

    /// <summary>The phone's whole Cart as it is now; it replaces what the phone published before.</summary>
    public sealed record CartRequest(IReadOnlyList<LineRequest> Lines);

    public sealed record CartLineDto(Guid MenuItemId, int Quantity, IReadOnlyList<Guid> OptionIds, string? Note);

    /// <param name="Me">The display name this phone joined with.</param>
    /// <param name="Carts">The other Guests' Carts with something in them; this phone's own stays on the phone.</param>
    /// <param name="Rounds">Every Round of the Table's open Order, oldest first.</param>
    public sealed record TableOrderDto(string Me, IReadOnlyList<GuestCartDto> Carts, IReadOnlyList<OrderRoundDto> Rounds);

    /// <param name="GuestId">Stays the same for one phone through the visit, whatever its name.</param>
    public sealed record GuestCartDto(Guid GuestId, string Guest, IReadOnlyList<CartLineDto> Lines);

    /// <param name="By">The display name of the Guest who sent it; empty when Staff sent it.</param>
    /// <param name="ByStaff">Whether Staff sent it for the Guests: the phones say "by Staff".</param>
    /// <param name="Mine">Whether the phone asking sent it.</param>
    /// <param name="Status">"WaitingForKitchen" once it has arrived, then "Cooking" and "Ready"; or "Voided".</param>
    /// <param name="EtaMinutes">While Cooking, the ETA the Kitchen gave.</param>
    /// <param name="ReadyInSeconds">While Cooking, how long until the ETA runs out; below 0 when late.</param>
    public sealed record OrderRoundDto(
        Guid Id,
        string By,
        bool ByStaff,
        bool Mine,
        DateTimeOffset SentAt,
        string Status,
        int? EtaMinutes,
        int? ReadyInSeconds,
        IReadOnlyList<OrderLineDto> Lines);

    /// <param name="Options">The picked Options' names, as they were when the Round arrived.</param>
    /// <param name="Voided">Staff Voided it: it stays on the list, crossed out, and counts toward nothing.</param>
    public sealed record OrderLineDto(
        Guid Id,
        Guid MenuItemId,
        Bilingual Name,
        int Quantity,
        IReadOnlyList<Bilingual> Options,
        string? Note,
        bool Voided);

    /// <summary>Picks copied from a sent Round, ready for this phone's Cart, and what was left out.</summary>
    public sealed record CopiedPicksDto(IReadOnlyList<CartLineDto> Lines, IReadOnlyList<SkippedPickDto> Skipped);

    /// <param name="Name">The line's name as it was sent.</param>
    /// <param name="Reason">
    /// "Voided", "SoldOut" or "NotOrderable" (Hidden, outside its Serving Hours, or its Options changed).
    /// </param>
    public sealed record SkippedPickDto(Bilingual Name, string Reason);

    public static void MapOrdering(this IEndpointRouteBuilder app)
    {
        var table = app.MapTableGroup();

        table.MapGet("/joined", async (string tableKey, HttpContext http, TableJoining joining) =>
            await joining.SeatAt(tableKey, http.DeviceToken()) is var seat && seat.Phone is { } phone
                ? new JoinedDto(true, phone.Name, false, null)
                : new JoinedDto(false, null, seat.Removed, seat.MovedToTableKey));
        table.MapPost("/join", JoinTable);
        table.MapPost("/rounds", SendRound);
        table.MapGet("/order", async (string tableKey, HttpContext http, TableOrder order) =>
            await order.View(tableKey, http.DeviceToken()).Answer(view => Results.Ok(ToDto(view))));
        table.MapPut("/cart", PublishCart);

        // Copying from a sent Round reads only: the Cart it fills lives on the phone.
        table.MapGet(
            "/rounds/{roundId:guid}/picks",
            (string tableKey, Guid roundId, HttpContext http, RoundCopying copying) =>
                copying.Copy(tableKey, http.DeviceToken(), roundId).Answer(c => Results.Ok(ToDto(c))));
        table.MapGet(
            "/rounds/{roundId:guid}/lines/{lineId:guid}/picks",
            (string tableKey, Guid roundId, Guid lineId, HttpContext http, RoundCopying copying) =>
                copying.Copy(tableKey, http.DeviceToken(), roundId, lineId).Answer(c => Results.Ok(ToDto(c))));

        app.MapKitchen();
        app.MapOrderCorrections();
    }

    private static async Task<IResult> JoinTable(
        string tableKey,
        TableCodeRequest request,
        HttpContext http,
        TableJoining joining) =>
        await joining.Join(tableKey, http.DeviceToken(), request.Code ?? "", request.Name)
            .Answer(phone => Results.Ok(new JoinedDto(Joined: true, phone.Name, Removed: false, MovedTo: null)));

    private static async Task<IResult> SendRound(
        string tableKey,
        RoundRequest request,
        HttpContext http,
        RoundSender sender,
        LiveHints hints)
    {
        var outcome = await sender.Send(
            tableKey,
            request.Id,
            http.DeviceToken(),
            http.Connection.RemoteIpAddress?.ToString() ?? "",
            ToLines(request.Lines));

        return await Sent(outcome, hints);
    }

    /// <summary>
    /// The answer to a sent Round, from a phone or from Staff: 201 when it arrived now, telling everyone who shows it;
    /// 200 when a retry finds it sent already.
    /// </summary>
    internal static async Task<IResult> Sent(Outcome<SentRound> outcome, LiveHints hints)
    {
        if (outcome is Outcome<SentRound>.Done { Value: { IsNew: true } sent })
        {
            await hints.RoundChanged(sent.Round.RestaurantId, sent.Visit);
        }

        return outcome.Answer(s => s.IsNew
            ? Results.Created($"/api/rounds/{s.Round.Id}", new RoundSent(s.Round.Id, s.Round.OrderId))
            : Results.Ok(new RoundSent(s.Round.Id, s.Round.OrderId)));
    }

    private static async Task<IResult> PublishCart(
        string tableKey,
        CartRequest request,
        HttpContext http,
        TableOrder order,
        LiveHints hints)
    {
        var outcome = await order.PublishCart(tableKey, http.DeviceToken(), ToLines(request.Lines));

        if (outcome is Outcome<TableVisit>.Done { Value: var visit })
        {
            await hints.TableChanged(visit);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    internal static List<LineToSend> ToLines(IReadOnlyList<LineRequest>? lines) =>
        (lines ?? [])
            .Select(l => new LineToSend(l.MenuItemId, l.Quantity, l.OptionIds ?? [], l.Note))
            .ToList();

    private static CopiedPicksDto ToDto(CopiedPicks copied) => new(
        copied.Lines.Select(l => new CartLineDto(l.MenuItemId, l.Quantity, l.OptionIds, l.Note)).ToList(),
        copied.Skipped.Select(s => new SkippedPickDto(s.Name, s.Reason.ToString())).ToList());

    private static TableOrderDto ToDto(TableOrderView view) => new(
        view.Me,
        view.Carts
            .Select(c => new GuestCartDto(
                c.GuestId,
                c.Guest,
                c.Lines.Select(l => new CartLineDto(l.MenuItemId, l.Quantity, l.OptionIds, l.Note)).ToList()))
            .ToList(),
        view.Rounds
            .Select(r => new OrderRoundDto(
                r.Round.Id,
                r.By,
                r.Round.ByStaff,
                r.Mine,
                r.Round.SentAt,
                r.Round.Status.ToString(),
                r.Round.EtaMinutes,
                r.ReadyInSeconds,
                r.Round.Lines
                    .OrderBy(l => l.Position)
                    .Select(l => new OrderLineDto(
                        l.Id,
                        l.MenuItemId,
                        l.Name,
                        l.Quantity,
                        l.Options.OrderBy(o => o.Position).Select(o => o.Name).ToList(),
                        l.Note,
                        l.Voided))
                    .ToList()))
            .ToList());
}
