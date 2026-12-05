using System.Security.Claims;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

public static class OrderingEndpoints
{
    public sealed record LineRequest(Guid MenuItemId, int Quantity);

    public sealed record RoundRequest(Guid Id, IReadOnlyList<LineRequest> Lines);

    public sealed record RoundSent(Guid RoundId, Guid OrderId);

    public static void MapOrdering(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/tables/{tableKey}/rounds", SendRound);

        app.MapGet("/api/kitchen/rounds", KitchenRounds).RequirePermission(StaffPermission.Kitchen);
    }

    private static async Task<IResult> SendRound(
        string tableKey,
        RoundRequest request,
        HttpContext http,
        RoundSender sender,
        LiveHints hints)
    {
        var lines = (request.Lines ?? [])
            .Select(l => new LineToSend(l.MenuItemId, l.Quantity))
            .ToList();

        var result = await sender.Send(tableKey, request.Id, http.DeviceToken(), lines);

        if (result is SendRoundResult.Sent { IsNew: true } sent)
        {
            await hints.KitchenRoundsChanged(sent.Round.RestaurantId);
        }

        return result switch
        {
            SendRoundResult.Sent { IsNew: true } s =>
                Results.Created($"/api/rounds/{s.Round.Id}", new RoundSent(s.Round.Id, s.Round.OrderId)),
            SendRoundResult.Sent s =>
                Results.Ok(new RoundSent(s.Round.Id, s.Round.OrderId)),
            SendRoundResult.TableNotFound =>
                Results.NotFound(),
            SendRoundResult.Rejected r =>
                Results.Problem(r.Reason, statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => throw new InvalidOperationException($"Unhandled result {result}."),
        };
    }

    /// <summary>The signed-in Staff member's own Restaurant: the session decides, never the URL.</summary>
    private static async Task<IResult> KitchenRounds(ClaimsPrincipal user, KitchenQueue queue) =>
        Results.Ok(await queue.RoundsFor(user.StaffRestaurantId()));
}
