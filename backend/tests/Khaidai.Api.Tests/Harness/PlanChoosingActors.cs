using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- Choosing a Plan at the Table, as the Guest app sees it ----

/// <summary>A Plan this phone opened for the Restaurant, as the Choose Plan sheet lists it.</summary>
/// <param name="Items">How many dishes everyone picked, all quantities added up.</param>
/// <param name="People">How many people pick in it.</param>
public sealed record OpenedPlanDto(string Key, string Name, int Items, int People);

/// <param name="Plan">A Plan Code, a Plan link, or a Plan's key, from the one box.</param>
public sealed record ChoosePlanRequest(string Plan);

/// <summary>A chosen Plan: the lines for this phone's Cart, and what changed since they were picked.</summary>
public sealed record ChosenPlanDto(string Name, IReadOnlyList<ChosenLineDto> Lines, PlanChangesDto Changes);

/// <param name="PickedBy">The display name of who picked it in the Plan.</param>
/// <param name="UnitPricePoisha">The Menu Item with its Options at today's prices.</param>
/// <param name="NotOrderable">"SoldOut" or "OutsideServingHours" when it can't be ordered now; null when it can.</param>
public sealed record ChosenLineDto(
    Guid MenuItemId,
    int Quantity,
    IReadOnlyList<Guid> OptionIds,
    string PickedBy,
    Bilingual Name,
    long UnitPricePoisha,
    string? NotOrderable);

/// <param name="Prices">Lines whose price changed since they were picked.</param>
/// <param name="NotOrderable">Lines that came in disabled, and why.</param>
/// <param name="Removed">Picks whose Menu Item is no longer on the Menu, left out.</param>
public sealed record PlanChangesDto(
    IReadOnlyList<PriceChangeDto> Prices,
    IReadOnlyList<NotOrderablePickDto> NotOrderable,
    IReadOnlyList<RemovedPickDto> Removed);

public sealed record PriceChangeDto(Bilingual Name, long WasPoisha, long NowPoisha);

/// <param name="AvailableFrom">Outside its Serving Hours, when they start again, "HH:mm".</param>
public sealed record NotOrderablePickDto(Bilingual Name, string Reason, string? AvailableFrom);

public sealed record RemovedPickDto(Bilingual Name, string PickedBy, string Because);

public static class ChoosePlanSheet
{
    /// <summary>The Plan's page loaded on the phone: the phone remembers the Plan, as the Guest app tells it to.</summary>
    public static async Task OpenPlanLink(this GuestPhone phone, string key) =>
        (await phone.Http.PostAsync($"{PlanScreens.PlanPath(key)}/openings", null)).EnsureSuccessStatusCode();

    public static Task<HttpResponseMessage> OpenedPlansResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/plans");

    /// <summary>The Plans this phone opened for the Table's Restaurant, newest first.</summary>
    public static async Task<IReadOnlyList<OpenedPlanDto>> OpenedPlans(this GuestPhone phone, string tableKey)
    {
        var response = await phone.OpenedPlansResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<OpenedPlanDto>>())!;
    }

    /// <summary>Chooses a Plan at the Table by what was typed or pasted in the one box.</summary>
    public static Task<HttpResponseMessage> ChoosePlanResponse(this GuestPhone phone, string tableKey, string plan) =>
        phone.Http.PostAsJsonAsync($"/api/tables/{tableKey}/plan-choices", new ChoosePlanRequest(plan));

    public static async Task<ChosenPlanDto> ChoosePlan(this GuestPhone phone, string tableKey, string plan)
    {
        var response = await phone.ChoosePlanResponse(tableKey, plan);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<ChosenPlanDto>())!;
    }
}
