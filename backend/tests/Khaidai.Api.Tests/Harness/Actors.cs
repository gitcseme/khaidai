using System.Net.Http.Json;
using System.Threading.Channels;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Khaidai.Api.Tests.Harness;

// ---- API contract as the apps see it ----

public sealed record MenuDto(string Restaurant, string Table, IReadOnlyList<MenuItemDto> Items);

public sealed record MenuItemDto(Guid Id, string NameEn, string? NameBn, long PricePoisha);

public sealed record LineRequest(Guid MenuItemId, int Quantity);

public sealed record RoundRequest(Guid Id, IReadOnlyList<LineRequest> Lines);

public sealed record RoundSent(Guid RoundId, Guid OrderId);

public sealed record KitchenRoundDto(
    Guid Id,
    Guid OrderId,
    string Table,
    DateTimeOffset SentAt,
    IReadOnlyList<KitchenLineDto> Lines);

public sealed record KitchenLineDto(string Name, int Quantity, long UnitPricePoisha);

// ---- Actors ----

public sealed class GuestPhone(HttpClient http)
{
    public HttpClient Http { get; } = http;

    public Task<HttpResponseMessage> OpenTable(string tableKey) => Http.GetAsync($"/api/tables/{tableKey}/menu");

    public async Task<MenuDto> Menu(string tableKey) =>
        (await Http.GetFromJsonAsync<MenuDto>($"/api/tables/{tableKey}/menu"))!;

    public Task<HttpResponseMessage> SendRound(string tableKey, Guid roundId, params LineRequest[] lines) =>
        Http.PostAsJsonAsync($"/api/tables/{tableKey}/rounds", new RoundRequest(roundId, lines));
}

public sealed class KitchenScreen : IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly HubConnection _hub;
    private readonly string _slug;
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();

    private KitchenScreen(HttpClient http, HubConnection hub, string slug)
    {
        _http = http;
        _hub = hub;
        _slug = slug;
    }

    public static async Task<KitchenScreen> Open(KhaidaiApp app, string restaurantSlug)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var screen = new KitchenScreen(app.CreateClient(), hub, restaurantSlug);
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        await hub.StartAsync();
        await hub.InvokeAsync("WatchKitchen", restaurantSlug);

        return screen;
    }

    public async Task<IReadOnlyList<KitchenRoundDto>> Rounds() =>
        (await _http.GetFromJsonAsync<List<KitchenRoundDto>>($"/api/restaurants/{_slug}/kitchen/rounds"))!;

    /// <summary>Waits for the next "something changed" hint pushed to this screen.</summary>
    public async Task<string> NextHint()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        return await _hints.Reader.ReadAsync(timeout.Token);
    }

    public async Task<bool> HeardAHintWithin(TimeSpan wait)
    {
        using var timeout = new CancellationTokenSource(wait);

        try
        {
            await _hints.Reader.ReadAsync(timeout.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync() => await _hub.DisposeAsync();

    private sealed record Hint(string Topic);
}

/// <summary>
/// Sets up Restaurants, Tables and Menus directly until the Admin and Menu editor APIs exist
/// (tickets 03, 05, 08). Each test makes its own Restaurant, so tests don't see each other's data.
/// </summary>
public sealed class Arrange(IServiceProvider services)
{
    public async Task<SeededRestaurant> Restaurant(params (string NameEn, long PriceTaka)[] items)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var restaurant = new Restaurant
        {
            Id = Guid.CreateVersion7(),
            NameEn = "Star Kabab",
            NameBn = "স্টার কাবাব",
            Slug = $"star-kabab-{suffix}",
        };

        var table = new Table
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            Label = "7",
            Key = $"t7{suffix}",
        };

        var menu = items
            .Select((item, position) => new MenuItem
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = restaurant.Id,
                NameEn = item.NameEn,
                PricePoisha = item.PriceTaka * 100,
                Position = position,
            })
            .ToList();

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();

        db.AddRange(restaurant, table);
        db.AddRange(menu);
        await db.SaveChangesAsync();

        return new SeededRestaurant(restaurant.Slug, table.Key, menu.ToDictionary(m => m.NameEn, m => m.Id));
    }

    public async Task MenuPrice(Guid menuItemId, long priceTaka)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();

        await db.MenuItems
            .Where(m => m.Id == menuItemId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PricePoisha, priceTaka * 100));
    }
}

public sealed record SeededRestaurant(string Slug, string TableKey, IReadOnlyDictionary<string, Guid> Items);
