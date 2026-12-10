using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Khaidai.Api.Tests.Harness;

// ---- Staff correcting an Order (Voids), sending Rounds for Guests, and Guests copying from sent Rounds ----

/// <param name="OrderId">The Table's open Order; null when none is open.</param>
/// <param name="Rounds">Every Round of the Table's open Order, oldest first; none when no Order is open.</param>
/// <param name="LastPaidBill">The Table's most recent paid Bill, which a Manager may reopen.</param>
/// <param name="ReopenedBills">The Table's reopened Bills, waiting to be settled again.</param>
public sealed record StaffTableOrderDto(
    Guid TableId,
    string Table,
    IReadOnlyList<StaffRoundDto> Rounds,
    Guid? OrderId = null,
    TableBillRefDto? LastPaidBill = null,
    IReadOnlyList<TableBillRefDto>? ReopenedBills = null);

/// <param name="By">The Guest who sent it, or the Staff member who sent it for the Guests.</param>
/// <param name="Status">"WaitingForKitchen", "Cooking", "Ready" or "Voided".</param>
public sealed record StaffRoundDto(
    Guid Id,
    string By,
    bool ByStaff,
    DateTimeOffset SentAt,
    string Status,
    IReadOnlyList<KitchenLineDto> Lines);

/// <summary>Picks copied from a sent Round, ready for this phone's Cart, and what was left out.</summary>
public sealed record CopiedPicksDto(IReadOnlyList<CartLineDto> Lines, IReadOnlyList<SkippedPickDto> Skipped);

/// <param name="Reason">"Voided", "SoldOut" or "NotOrderable" (Hidden, outside its Serving Hours, or its Options changed).</param>
public sealed record SkippedPickDto(Bilingual Name, string Reason);

public static class OrderCorrections
{
    public static Task<HttpResponseMessage> VoidItem(this StaffDevice device, Guid roundId, Guid lineId, string reason) =>
        device.Http.PostAsJsonAsync($"/api/staff/rounds/{roundId}/lines/{lineId}/void", new VoidRequest(reason));

    public static Task<HttpResponseMessage> TableOrderResponse(this StaffDevice device, Guid tableId) =>
        device.Http.GetAsync($"/api/staff/tables/{tableId}/order");

    public static async Task<StaffTableOrderDto> TableOrder(this StaffDevice device, Guid tableId)
    {
        var response = await device.TableOrderResponse(tableId);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<StaffTableOrderDto>())!;
    }

    /// <summary>A Round a Waiter, Cashier or Manager sends from the Staff app, for Guests without a phone.</summary>
    public static Task<HttpResponseMessage> SendRoundForGuests(
        this StaffDevice device,
        Guid tableId,
        Guid roundId,
        params LineRequest[] lines) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/rounds", new RoundRequest(roundId, lines));

    /// <summary>The id of the seeded Restaurant's Table, as Staff see it on the Tables screen.</summary>
    public static async Task<Guid> TableId(this StaffDevice device, SeededRestaurant restaurant) =>
        (await device.Tables()).Single(t => t.Key == restaurant.TableKey).Id;

    /// <summary>"Copy <Guest>'s picks to my Cart": a whole sent Round.</summary>
    public static Task<HttpResponseMessage> CopyRound(this GuestPhone phone, string tableKey, Guid roundId) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/rounds/{roundId}/picks");

    /// <summary>"+ Me too" on one line of a sent Round.</summary>
    public static Task<HttpResponseMessage> MeToo(this GuestPhone phone, string tableKey, Guid roundId, Guid lineId) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/rounds/{roundId}/lines/{lineId}/picks");

    public static async Task<CopiedPicksDto> Copied(this Task<HttpResponseMessage> copying)
    {
        var response = await copying;
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CopiedPicksDto>())!;
    }
}

/// <summary>A Table's Order open in the Staff app, listening for its Restaurant's hints that Rounds changed.</summary>
public sealed class TableOrderScreen : IAsyncDisposable
{
    private readonly HubConnection _hub;
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();

    private TableOrderScreen(HubConnection hub) => _hub = hub;

    public static async Task<TableOrderScreen> Open(KhaidaiApp app, StaffDevice device)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => device.Handler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var screen = new TableOrderScreen(hub);
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        try
        {
            await hub.StartAsync();
            await hub.InvokeAsync("WatchTableOrders");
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
