using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Khaidai.Api.Tests.Harness;

// ---- Plans, as the Guest app sees them from a distance ----

/// <param name="Name">The Plan's name, such as "Friday at Star Kabab".</param>
/// <param name="Me">The display name of the Guest starting it, the Plan's first person.</param>
/// <param name="Lines">Their first picks, such as the dish whose "+ Plan" started it.</param>
public sealed record StartPlanRequest(string Name, string Me, IReadOnlyList<PickRequest>? Lines = null);

public sealed record JoinPlanRequest(string Name);

/// <param name="OptionIds">The Options picked for this line; none when left out.</param>
public sealed record PickRequest(Guid MenuItemId, int Quantity, IReadOnlyList<Guid>? OptionIds = null);

public sealed record PicksRequest(IReadOnlyList<PickRequest> Lines);

/// <param name="Key">The Plan's unguessable id, in its URL khaidai.app/p/&lt;key&gt;.</param>
/// <param name="Code">The short code that brings the Plan back at its Restaurant.</param>
/// <param name="AvailableUntil">When the Plan is deleted, unless it changes before.</param>
/// <param name="Me">This phone's display name in the Plan; null while it hasn't joined.</param>
/// <param name="People">Everyone picking, this phone's person first.</param>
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
/// <param name="OnMenu">False once the Menu Item or one of its Options is no longer on the Menu; then it counts for nothing.</param>
public sealed record PlanLineDto(
    Guid MenuItemId,
    IReadOnlyList<Guid> OptionIds,
    int Quantity,
    Bilingual Name,
    IReadOnlyList<Bilingual> Options,
    long UnitPricePoisha,
    long TotalPoisha,
    bool OnMenu);

/// <summary>The Bill the whole Plan would come to at today's prices, worked out as a Table's Bill is.</summary>
public sealed record PlanEstimateDto(
    long SubtotalPoisha,
    int ServiceChargePercent,
    long ServiceChargePoisha,
    int VatPercent,
    bool PricesIncludeVat,
    long VatPoisha,
    long RoundingPoisha,
    long TotalPoisha);

public static class PlanScreens
{
    public static string PlanPath(string key) => $"/api/plans/{key}";

    /// <summary>From a Restaurant's public page, the first "+ Plan" starts a Plan.</summary>
    public static Task<HttpResponseMessage> StartPlanResponse(
        this GuestPhone phone,
        string slug,
        string name,
        string me,
        params PickRequest[] lines) =>
        phone.Http.PostAsJsonAsync($"/api/restaurants/{slug}/plans", new StartPlanRequest(name, me, lines));

    public static async Task<PlanDto> StartPlan(
        this GuestPhone phone,
        SeededRestaurant restaurant,
        string name = "Friday at Star Kabab",
        string me = "Asha")
    {
        var response = await phone.StartPlanResponse(restaurant.Slug, name, me);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PlanDto>())!;
    }

    /// <summary>Opens a Plan by its URL, as anyone with the link may.</summary>
    public static Task<HttpResponseMessage> OpenPlanResponse(this GuestPhone phone, string key) =>
        phone.Http.GetAsync(PlanPath(key));

    public static async Task<PlanDto> OpenPlan(this GuestPhone phone, string key)
    {
        var response = await phone.OpenPlanResponse(key);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PlanDto>())!;
    }

    public static Task<HttpResponseMessage> JoinPlanResponse(this GuestPhone phone, string key, string name) =>
        phone.Http.PostAsJsonAsync($"{PlanPath(key)}/people", new JoinPlanRequest(name));

    /// <summary>A phone opens the Plan's link and joins it under <paramref name="name"/>.</summary>
    public static async Task<GuestPhone> JoinedPlan(this KhaidaiApp app, string key, string name)
    {
        var phone = app.NewGuestPhone();
        (await phone.JoinPlanResponse(key, name)).EnsureSuccessStatusCode();

        return phone;
    }

    /// <summary>The phone's picks in the Plan become these lines, replacing what it picked before.</summary>
    public static Task<HttpResponseMessage> PickResponse(this GuestPhone phone, string key, params PickRequest[] lines) =>
        phone.Http.PutAsJsonAsync($"{PlanPath(key)}/picks", new PicksRequest(lines));

    public static async Task Pick(this GuestPhone phone, string key, params PickRequest[] lines) =>
        (await phone.PickResponse(key, lines)).EnsureSuccessStatusCode();

    /// <summary>A phone's Plan screen, listening for the Plan's hints.</summary>
    public static Task<PlanScreen> OpenPlanScreen(this GuestPhone phone, KhaidaiApp app, string key) =>
        PlanScreen.Open(app, phone, key);
}

/// <summary>A phone's live connection to a Plan: it hears when someone changed it, then reloads.</summary>
public sealed class PlanScreen : IAsyncDisposable
{
    private readonly HubConnection _hub;
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();

    private PlanScreen(HubConnection hub) => _hub = hub;

    public static async Task<PlanScreen> Open(KhaidaiApp app, GuestPhone phone, string key)
    {
        var token = await phone.DeviceToken();
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.Headers["X-Device-Token"] = token;
            })
            .Build();

        var screen = new PlanScreen(hub);
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        try
        {
            await hub.StartAsync();
            await hub.InvokeAsync("WatchPlan", key);
        }
        catch
        {
            await hub.DisposeAsync();
            throw;
        }

        return screen;
    }

    public async Task<string> NextHint()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        return await _hints.Reader.ReadAsync(timeout.Token);
    }

    public async ValueTask DisposeAsync() => await _hub.DisposeAsync();

    private sealed record Hint(string Topic);
}
