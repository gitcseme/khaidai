using Khaidai.Core;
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

    public sealed record TableCodeRequest(string Code);

    /// <param name="Joined">Whether this phone entered the Table Code for the Table's current visit.</param>
    public sealed record JoinedDto(bool Joined);

    public static void MapOrdering(this IEndpointRouteBuilder app)
    {
        var table = app.MapTableGroup();

        table.MapGet("/joined", async (string tableKey, HttpContext http, TableJoining joining) =>
            new JoinedDto(await joining.IsJoined(tableKey, http.DeviceToken())));
        table.MapPost("/join", JoinTable);
        table.MapPost("/rounds", SendRound);

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        app.MapStaffGroup("/api/kitchen")
            .MapGet("/rounds", async (KitchenQueue queue) => Results.Ok(await queue.Rounds()))
            .RequirePermission(StaffPermission.Kitchen);
    }

    private static async Task<IResult> JoinTable(
        string tableKey,
        TableCodeRequest request,
        HttpContext http,
        TableJoining joining) =>
        await joining.Join(tableKey, http.DeviceToken(), request.Code ?? "")
            .Answer(_ => Results.Ok(new JoinedDto(Joined: true)));

    private static async Task<IResult> SendRound(
        string tableKey,
        RoundRequest request,
        HttpContext http,
        RoundSender sender,
        LiveHints hints)
    {
        var lines = (request.Lines ?? [])
            .Select(l => new LineToSend(l.MenuItemId, l.Quantity, l.OptionIds ?? [], l.Note))
            .ToList();

        var outcome = await sender.Send(tableKey, request.Id, http.DeviceToken(), lines);

        if (outcome is Outcome<SentRound>.Done { Value: { IsNew: true } sent })
        {
            await hints.KitchenRoundsChanged(sent.Round.RestaurantId);
        }

        return outcome.Answer(s => s.IsNew
            ? Results.Created($"/api/rounds/{s.Round.Id}", new RoundSent(s.Round.Id, s.Round.OrderId))
            : Results.Ok(new RoundSent(s.Round.Id, s.Round.OrderId)));
    }
}
