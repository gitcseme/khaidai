using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Khaidai.Api.Tests.Harness;

// ---- The Bill's API contract: what a Manager sets, what every phone at the Table sees, and Bill requests ----

/// <param name="VatPercent">0 (none), 5 or 15.</param>
/// <param name="PricesIncludeVat">Menu prices include VAT: it is extracted from them, not added.</param>
/// <param name="ServiceChargePercent">0 to 20, of the subtotal.</param>
/// <param name="Bin">The Restaurant's VAT Business Identification Number, on its paid Bills; null until set.</param>
public sealed record BillSettingsDto(int VatPercent, bool PricesIncludeVat, int ServiceChargePercent, string? Bin = null);

/// <summary>
/// The Bill of the Table's open Order, in poisha. <paramref name="RoundingPoisha"/> takes the total down to whole
/// taka, so it is 0 or below.
/// </summary>
public sealed record BillDto(
    IReadOnlyList<BillLineDto> Lines,
    long SubtotalPoisha,
    int ServiceChargePercent,
    long ServiceChargePoisha,
    int VatPercent,
    bool PricesIncludeVat,
    long VatPoisha,
    long RoundingPoisha,
    long TotalPoisha,
    bool BillRequested,
    long DiscountPoisha = 0);

/// <param name="Options">The picked Options' names, as they were when the Round arrived.</param>
public sealed record BillLineDto(
    Bilingual Name,
    IReadOnlyList<Bilingual> Options,
    int Quantity,
    long UnitPricePoisha,
    long TotalPoisha);

/// <summary>A Table whose Guests asked for the Bill, lit up for Waiters, Cashiers and Managers.</summary>
public sealed record BillRequestDto(Guid TableId, string Table, DateTimeOffset BillRequestedAt);

public static class BillWork
{
    public const string BillSettingsPath = "/api/staff/settings/bill";

    public const string BillRequestsPath = "/api/staff/bill-requests";

    public static Task<HttpResponseMessage> BillSettingsResponse(this StaffDevice device) =>
        device.Http.GetAsync(BillSettingsPath);

    public static async Task<BillSettingsDto> BillSettings(this StaffDevice device)
    {
        var response = await device.BillSettingsResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<BillSettingsDto>())!;
    }

    public static Task<HttpResponseMessage> ChangeBillSettings(
        this StaffDevice device,
        int vatPercent,
        bool pricesIncludeVat,
        int serviceChargePercent,
        string? bin = null) =>
        device.Http.PutAsJsonAsync(
            BillSettingsPath,
            new BillSettingsDto(vatPercent, pricesIncludeVat, serviceChargePercent, bin));

    /// <summary>The Restaurant's first Owner sets how its Bills are worked out.</summary>
    public static async Task BillSettings(
        this KhaidaiApp app,
        SeededRestaurant restaurant,
        int vatPercent,
        bool pricesIncludeVat,
        int serviceChargePercent) =>
        (await (await app.SignedInStaff(restaurant, StaffRole.Owner))
            .ChangeBillSettings(vatPercent, pricesIncludeVat, serviceChargePercent))
        .EnsureSuccessStatusCode();

    public static Task<HttpResponseMessage> BillResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/bill");

    public static async Task<BillDto> Bill(this GuestPhone phone, string tableKey)
    {
        var response = await phone.BillResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<BillDto>())!;
    }

    /// <summary>"Ask for the Bill" on a phone at the Table.</summary>
    public static Task<HttpResponseMessage> AskForTheBill(this GuestPhone phone, string tableKey) =>
        phone.Http.PostAsync($"/api/tables/{tableKey}/bill-request", null);

    public static Task<HttpResponseMessage> BillRequestsResponse(this StaffDevice device) =>
        device.Http.GetAsync(BillRequestsPath);

    public static async Task<IReadOnlyList<BillRequestDto>> BillRequests(this StaffDevice device)
    {
        var response = await device.BillRequestsResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<BillRequestDto>>())!;
    }

    /// <summary>The Tables screen of a Waiter, Cashier or Manager, listening for Bill requests.</summary>
    public static Task<BillRequestsScreen> OpenBillRequestsScreen(this StaffDevice device, KhaidaiApp app) =>
        BillRequestsScreen.Open(app, device);
}

/// <summary>A Staff screen that lights up Tables asking for the Bill: HTTP for state, SignalR for hints.</summary>
public sealed class BillRequestsScreen : IAsyncDisposable
{
    private readonly HubConnection _hub;
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();

    private BillRequestsScreen(HubConnection hub) => _hub = hub;

    public static async Task<BillRequestsScreen> Open(KhaidaiApp app, StaffDevice device)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => device.Handler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var screen = new BillRequestsScreen(hub);
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        try
        {
            await hub.StartAsync();
            await hub.InvokeAsync("WatchBillRequests");
        }
        catch
        {
            await hub.DisposeAsync();
            throw;
        }

        return screen;
    }

    /// <summary>Waits for the next "something changed" hint pushed to this screen.</summary>
    public async Task<string> NextHint()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        return await _hints.Reader.ReadAsync(timeout.Token);
    }

    public async ValueTask DisposeAsync() => await _hub.DisposeAsync();

    private sealed record Hint(string Topic);
}
