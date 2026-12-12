using Khaidai.Core;
using Khaidai.Core.Menu;
using Khaidai.Core.Planning;

namespace Khaidai.Api.Modules;

/// <summary>
/// Plans made from a distance: started from a Restaurant's public page, then opened, joined and picked by anyone with
/// the Plan's link. Nothing here reaches the Restaurant.
/// </summary>
public static class PlanEndpoints
{
    /// <param name="Me">The display name of the Guest starting it, the Plan's first person.</param>
    /// <param name="Lines">Their first picks, such as the dish whose "+ Plan" started it.</param>
    public sealed record StartPlanRequest(string? Name, string? Me, IReadOnlyList<PickRequest>? Lines);

    public sealed record JoinPlanRequest(string? Name);

    public sealed record PickRequest(Guid MenuItemId, int Quantity, IReadOnlyList<Guid>? OptionIds);

    public sealed record PicksRequest(IReadOnlyList<PickRequest>? Lines);

    /// <param name="Key">The Plan's unguessable id, in its URL khaidai.app/p/&lt;key&gt;.</param>
    /// <param name="Code">The short code that brings the Plan back at its Restaurant.</param>
    /// <param name="AvailableUntil">When the Plan is deleted, unless it changes before.</param>
    /// <param name="Me">This phone's display name in the Plan; null while it hasn't joined.</param>
    /// <param name="People">Everyone picking, this phone's person first.</param>
    /// <param name="EstimatedBill">The whole Plan's Bill at today's prices, worked out as a Table's Bill is.</param>
    public sealed record PlanDto(
        string Key,
        string Code,
        string Name,
        PlanRestaurantDto Restaurant,
        DateTimeOffset AvailableUntil,
        string? Me,
        IReadOnlyList<PlanPersonDto> People,
        PlanEstimateDto EstimatedBill);

    /// <param name="Slug">Its public link, khaidai.app/r/&lt;slug&gt;, whose Menu the Plan picks from.</param>
    public sealed record PlanRestaurantDto(Bilingual Name, string Slug);

    /// <param name="Mine">Whether this is the phone looking.</param>
    /// <param name="TotalPoisha">The plain sum of their picks at today's prices, without VAT or service charge.</param>
    public sealed record PlanPersonDto(Guid Id, string Name, bool Mine, IReadOnlyList<PlanLineDto> Lines, long TotalPoisha);

    /// <param name="UnitPricePoisha">The Menu Item with its Options at today's prices.</param>
    /// <param name="OnMenu">False once the Menu Item or one of its Options is no longer on the Menu; it then counts for nothing.</param>
    public sealed record PlanLineDto(
        Guid MenuItemId,
        IReadOnlyList<Guid> OptionIds,
        int Quantity,
        Bilingual Name,
        IReadOnlyList<Bilingual> Options,
        long UnitPricePoisha,
        long TotalPoisha,
        bool OnMenu);

    /// <summary>A Bill's sums without its lines: <paramref name="RoundingPoisha"/> takes the total down to whole taka.</summary>
    public sealed record PlanEstimateDto(
        long SubtotalPoisha,
        int ServiceChargePercent,
        long ServiceChargePoisha,
        int VatPercent,
        bool PricesIncludeVat,
        long VatPoisha,
        long RoundingPoisha,
        long TotalPoisha);

    public static void MapPlans(this IEndpointRouteBuilder app)
    {
        app.MapPublicRestaurantGroup().MapPost("/plans", async (StartPlanRequest request, HttpContext http, Plans plans) =>
            await plans.Start(http.DeviceToken(), request.Name, request.Me, ToPicks(request.Lines))
                .Answer(view => Results.Created($"/api/plans/{view.Plan.Key}", ToDto(view))));

        var plan = app.MapPlanGroup();

        plan.MapGet("", async (string planKey, HttpContext http, Plans plans) =>
            await plans.View(planKey, http.DeviceToken()).Answer(view => Results.Ok(ToDto(view))));

        plan.MapPost("/people", async (string planKey, JoinPlanRequest request, HttpContext http, Plans plans, LiveHints hints) =>
            await AnswerAndHint(await plans.Join(planKey, http.DeviceToken(), request.Name), hints));

        plan.MapPut("/picks", async (string planKey, PicksRequest request, HttpContext http, Plans plans, LiveHints hints) =>
            await AnswerAndHint(
                await plans.ChangePicks(
                    planKey,
                    http.DeviceToken(),
                    ToPicks(request.Lines)),
                hints));
    }

    /// <summary>Everyone on the Plan's screen reloads it; the phone that changed it has it already.</summary>
    private static async Task<IResult> AnswerAndHint(Outcome<PlanView> outcome, LiveHints hints)
    {
        if (outcome is Outcome<PlanView>.Done { Value: var view })
        {
            await hints.PlanChanged(view.Plan.Id);
        }

        return outcome.Answer(view => Results.Ok(ToDto(view)));
    }

    private static List<PlanPick> ToPicks(IReadOnlyList<PickRequest>? lines) =>
        (lines ?? [])
            .Select(l => new PlanPick { MenuItemId = l.MenuItemId, Quantity = l.Quantity, OptionIds = (l.OptionIds ?? []).ToList() })
            .ToList();

    private static PlanDto ToDto(PlanView view) => new(
        view.Plan.Key,
        view.Plan.Code,
        view.Plan.Name,
        new PlanRestaurantDto(new Bilingual(view.Restaurant.NameEn, view.Restaurant.NameBn), view.Restaurant.Slug),
        view.Plan.AvailableUntil,
        view.Me,
        view.People
            .Select(p => new PlanPersonDto(
                p.Person.Id,
                p.Person.Name,
                p.Mine,
                p.Lines
                    .Select(l => new PlanLineDto(
                        l.Pick.MenuItemId,
                        l.Pick.OptionIds,
                        l.Pick.Quantity,
                        l.Name,
                        l.Options,
                        l.UnitPricePoisha,
                        l.TotalPoisha,
                        l.OnMenu))
                    .ToList(),
                p.TotalPoisha))
            .ToList(),
        new PlanEstimateDto(
            view.EstimatedBill.SubtotalPoisha,
            view.EstimatedBill.Rules.ServiceChargePercent,
            view.EstimatedBill.ServiceChargePoisha,
            view.EstimatedBill.Rules.VatPercent,
            view.EstimatedBill.Rules.PricesIncludeVat,
            view.EstimatedBill.VatPoisha,
            view.EstimatedBill.RoundingPoisha,
            view.EstimatedBill.TotalPoisha));
}
