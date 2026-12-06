using System.Net;
using System.Net.Http.Json;
using System.Threading.Channels;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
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

public sealed record PhonePinRequest(string Phone, string Pin);

public sealed record PinRequest(string Pin);

public sealed record StaffMeDto(string Name, string RestaurantSlug, IReadOnlyList<string> Roles);

/// <summary>The Roles of the spec's Role table, as the harness names them.</summary>
public enum StaffRole
{
    Kitchen,
    Waiter,
    Cashier,
    Manager,
    Owner,
}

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

/// <summary>A browser on some device: it keeps its cookies, so whoever signs in on it stays signed in.</summary>
public abstract class Device(KhaidaiApp app)
{
    private readonly CookieContainer _cookies = new();

    public HttpClient Http => field ??= new HttpClient(Handler()) { BaseAddress = app.Server.BaseAddress };

    /// <summary>A handler that sends and keeps this device's cookies, for HTTP and the live hub alike.</summary>
    internal HttpMessageHandler Handler() =>
        new CookieContainerHandler(_cookies) { InnerHandler = app.Server.CreateHandler() };
}

/// <summary>A device in the Restaurant (tablet, phone or PC) running the Staff app.</summary>
public sealed class StaffDevice(KhaidaiApp app) : Device(app)
{
    public Task<HttpResponseMessage> SignIn(string phone, string pin) =>
        Http.PostAsJsonAsync("/api/staff/sign-in", new PhonePinRequest(phone, pin));

    public Task<HttpResponseMessage> ChoosePin(string phone, string pin) =>
        Http.PostAsJsonAsync("/api/staff/choose-pin", new PhonePinRequest(phone, pin));

    public Task<HttpResponseMessage> SignOut() => Http.PostAsync("/api/staff/sign-out", null);

    public Task<HttpResponseMessage> StepUp(string pin) =>
        Http.PostAsJsonAsync("/api/staff/step-up", new PinRequest(pin));

    /// <summary>The harness's stand-in for a sensitive action, until the real ones exist.</summary>
    public Task<HttpResponseMessage> SensitiveAction() => Http.PostAsync(SensitiveActionProbe.Path, null);

    public const string KitchenRoundsPath = "/api/kitchen/rounds";

    public Task<HttpResponseMessage> MeResponse() => Http.GetAsync("/api/staff/me");

    public Task<HttpResponseMessage> KitchenRoundsResponse() => Http.GetAsync(KitchenRoundsPath);

    public async Task<StaffMeDto> Me()
    {
        var response = await MeResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<StaffMeDto>())!;
    }
}

public sealed class KitchenScreen : IAsyncDisposable
{
    private readonly StaffDevice _device;
    private readonly HubConnection _hub;
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();

    private KitchenScreen(StaffDevice device, HubConnection hub)
    {
        _device = device;
        _hub = hub;
    }

    /// <summary>Opens the Kitchen screen on a device; the Restaurant is that of whoever is signed in on it.</summary>
    public static async Task<KitchenScreen> Open(KhaidaiApp app, StaffDevice device)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => device.Handler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var screen = new KitchenScreen(device, hub);
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        try
        {
            await hub.StartAsync();
            await hub.InvokeAsync("WatchKitchen");
        }
        catch
        {
            await hub.DisposeAsync();
            throw;
        }

        return screen;
    }

    public async Task<IReadOnlyList<KitchenRoundDto>> Rounds() =>
        (await _device.Http.GetFromJsonAsync<List<KitchenRoundDto>>(StaffDevice.KitchenRoundsPath))!;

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
        await db.ScopeTo(restaurant.Id);
        await db.SaveChangesAsync();

        return new SeededRestaurant(restaurant.Slug, table.Key, menu.ToDictionary(m => m.NameEn, m => m.Id));
    }

    public async Task MenuPrice(SeededRestaurant restaurant, string item, long priceTaka)
    {
        await using var scope = services.CreateAsyncScope();
        var db = await ScopedTo(scope, restaurant);

        await db.MenuItems
            .Where(m => m.Id == restaurant.Items[item])
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PricePoisha, priceTaka * 100));
    }

    /// <summary>A Staff member with a PIN already chosen, until Managers can add Staff (ticket #4).</summary>
    public Task<SeededStaff> Staff(SeededRestaurant restaurant, string name, string pin, params StaffRole[] roles) =>
        AddStaff(restaurant, name, pin, roles);

    /// <summary>A Staff member just added, who hasn't chosen a PIN yet, until Managers add Staff (ticket #4).</summary>
    public Task<SeededStaff> NewStaff(SeededRestaurant restaurant, string name, params StaffRole[] roles) =>
        AddStaff(restaurant, name, pin: null, roles);

    /// <summary>A Manager clearing a Staff member's PIN, until the Staff screens exist (ticket #4).</summary>
    public async Task ClearPin(SeededStaff staff)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        await db.ScopeToRestaurantOfStaff(staff.Phone);
        var member = await db.StaffMembers.SingleAsync(s => s.Phone == staff.Phone);
        member.ClearPin(now);
        await db.SaveChangesAsync();
    }

    private async Task<SeededStaff> AddStaff(SeededRestaurant restaurant, string name, string? pin, StaffRole[] roles)
    {
        await using var scope = services.CreateAsyncScope();
        var db = await ScopedTo(scope, restaurant);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        var member = StaffMember.Add(
            db.RestaurantId!.Value,
            name,
            NewPhone(),
            roles.Aggregate(StaffRoles.None, (all, role) => all | Enum.Parse<StaffRoles>(role.ToString())),
            now);

        if (pin is not null)
        {
            member.ChoosePin(pin, now);
        }

        db.Add(member);
        await db.SaveChangesAsync();

        return new SeededStaff(member.Phone);
    }

    private static string NewPhone() => $"017{Random.Shared.Next(0, 100_000_000):D8}";

    /// <summary>The app's database, working for <paramref name="restaurant"/> as a request of its own would.</summary>
    private static async Task<KhaidaiDb> ScopedTo(AsyncServiceScope scope, SeededRestaurant restaurant)
    {
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();
        await db.ScopeTo(await db.Restaurants.Where(r => r.Slug == restaurant.Slug).Select(r => r.Id).SingleAsync());

        return db;
    }
}

public sealed record SeededStaff(string Phone);

public sealed record SeededRestaurant(string Slug, string TableKey, IReadOnlyDictionary<string, Guid> Items);
