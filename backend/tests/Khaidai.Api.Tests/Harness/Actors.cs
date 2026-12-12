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
using StoredText = Khaidai.Core.Menu.Bilingual;

namespace Khaidai.Api.Tests.Harness;

// ---- API contract as the apps see it ----

/// <param name="DefaultLanguage">"en" or "bn": what the Guest sees first.</param>
public sealed record MenuDto(
    Bilingual Restaurant,
    string Table,
    string DefaultLanguage,
    IReadOnlyList<MenuCategoryDto> Categories)
{
    /// <summary>Every Menu Item, Category after Category.</summary>
    public IReadOnlyList<MenuItemDto> Items => Categories.SelectMany(c => c.Items).ToList();
}

/// <param name="ServingHours">When its Menu Items can be ordered at the Table; null for all day.</param>
/// <param name="Colour">"#rrggbb": a Menu Item of it with no photo shows its initials on it.</param>
public sealed record MenuCategoryDto(
    Guid Id,
    Bilingual Name,
    ServingHoursDto? ServingHours,
    IReadOnlyList<MenuItemDto> Items,
    string Colour);

/// <param name="Tags">From the fixed list: "Vegetarian", "ContainsBeef", "ContainsSeafood", "ContainsNuts".</param>
/// <param name="SpiceLevel">0 to 3; null when the Restaurant didn't say.</param>
/// <param name="AvailableFrom">Outside its Category's Serving Hours: when it can be ordered again, "HH:mm".</param>
/// <param name="Popular">Among the Restaurant's most ordered over the past week, counted by paid Orders.</param>
public sealed record MenuItemDto(
    Guid Id,
    Bilingual Name,
    Bilingual ShortDescription,
    Bilingual LongDescription,
    Bilingual Ingredients,
    long PricePoisha,
    int? ServesMin,
    int? ServesMax,
    IReadOnlyList<OptionGroupDto> OptionGroups,
    IReadOnlyList<string> Tags,
    int? SpiceLevel,
    bool Recommended,
    bool Popular,
    bool SoldOut,
    string? AvailableFrom,
    IReadOnlyList<MenuPhotoDto> Photos,
    MenuVideoDto? Video);

/// <summary>A Menu Item's photo in the sizes Guests see; the first one is its thumbnail on the Menu.</summary>
public sealed record MenuPhotoDto(string ThumbnailUrl, string LargeUrl);

/// <summary>A Menu Item's video, once it is ready: its poster, its length, and the two sizes a phone picks from.</summary>
public sealed record MenuVideoDto(string PosterUrl, double Seconds, MenuVideoFileDto Small, MenuVideoFileDto Large);

/// <param name="Bytes">How much a Guest downloads to watch it.</param>
public sealed record MenuVideoFileDto(string Url, long Bytes, int Width, int Height);

/// <param name="OptionIds">The Options picked for this line; none when left out.</param>
/// <param name="Note">The Guest's note for the Kitchen, such as "less oil".</param>
public sealed record LineRequest(
    Guid MenuItemId,
    int Quantity,
    IReadOnlyList<Guid>? OptionIds = null,
    string? Note = null);

public sealed record RoundRequest(Guid Id, IReadOnlyList<LineRequest> Lines);

public sealed record RoundSent(Guid RoundId, Guid OrderId);

/// <param name="By">The display name of the Guest who sent it, or of the Staff member who sent it for Guests.</param>
/// <param name="ByStaff">Whether a Staff member sent it for the Guests.</param>
/// <param name="Status">"WaitingForKitchen", "Cooking", "Ready" or "Voided".</param>
/// <param name="EtaMinutes">While Cooking, the ETA last given.</param>
/// <param name="ReadyInSeconds">While Cooking, how long until the ETA runs out, when this was read.</param>
/// <param name="Undo">What this screen may undo now; null when nothing.</param>
/// <param name="VoidReason">When Voided, why.</param>
public sealed record KitchenRoundDto(
    Guid Id,
    Guid OrderId,
    string Table,
    string By,
    bool ByStaff,
    DateTimeOffset SentAt,
    string Status,
    int? EtaMinutes,
    int? ReadyInSeconds,
    KitchenUndoDto? Undo,
    string? VoidReason,
    IReadOnlyList<KitchenLineDto> Lines);

/// <param name="Options">The picked Options' names, as they were when the Round arrived.</param>
/// <param name="VoidReason">When Staff Voided the item, why; null while it stands.</param>
public sealed record KitchenLineDto(
    Guid Id,
    string Name,
    int Quantity,
    long UnitPricePoisha,
    IReadOnlyList<string> Options,
    string? Note,
    string? VoidReason);

public sealed record SoldOutRequest(bool SoldOut);

/// <summary>The Menu as Kitchen marks it Sold Out: every Menu Item Guests see, by Category.</summary>
public sealed record SoldOutCategoryDto(Guid Id, Bilingual Name, IReadOnlyList<SoldOutItemDto> Items);

public sealed record SoldOutItemDto(Guid Id, Bilingual Name, bool SoldOut);

public sealed record PhonePinRequest(string Phone, string Pin);

public sealed record PinRequest(string Pin);

/// <param name="Permissions">What the Staff member's Roles allow, as the API names its permissions.</param>
/// <param name="ManageableRoles">The Roles they may give on the Team screen, and whose holders they may manage.</param>
public sealed record StaffMeDto(
    string Name,
    string RestaurantSlug,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> ManageableRoles);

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

    /// <summary>
    /// The phone's requests now come from <paramref name="ipAddress"/>, as the Guest app's server tells the API when
    /// it passes them on: the phone moved from the Restaurant's Wi-Fi to mobile data, say.
    /// </summary>
    public GuestPhone FromAddress(string ipAddress)
    {
        Http.DefaultRequestHeaders.Remove("X-Forwarded-For");
        Http.DefaultRequestHeaders.Add("X-Forwarded-For", ipAddress);

        return this;
    }
}

/// <summary>A browser on some device: it keeps its cookies, so whoever signs in on it stays signed in.</summary>
public abstract class Device(KhaidaiApp app)
{
    private readonly CookieContainer _cookies = new();

    public HttpClient Http => field ??= new HttpClient(Handler()) { BaseAddress = app.Server.BaseAddress };

    /// <summary>A handler that sends and keeps this device's cookies, for HTTP and the live hub alike.</summary>
    internal HttpMessageHandler Handler() =>
        new CookieContainerHandler(_cookies) { InnerHandler = app.Server.CreateHandler() };

    /// <summary>Signs a Staff member in on this device, whatever else it is used for.</summary>
    public Task<HttpResponseMessage> SignIn(string phone, string pin) =>
        Http.PostAsJsonAsync("/api/staff/sign-in", new PhonePinRequest(phone, pin));
}

/// <summary>A device in the Restaurant (tablet, phone or PC) running the Staff app.</summary>
public sealed class StaffDevice(KhaidaiApp app) : Device(app)
{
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

    public const string KitchenMenuPath = "/api/kitchen/menu";

    /// <summary>Marks a Menu Item Sold Out on the Kitchen screen, or puts it back on sale.</summary>
    public Task<HttpResponseMessage> MarkSoldOut(Guid menuItemId, bool soldOut = true) =>
        Http.PutAsJsonAsync($"{KitchenMenuPath}/{menuItemId}/sold-out", new SoldOutRequest(soldOut));

    public Task<HttpResponseMessage> KitchenMenuResponse() => Http.GetAsync(KitchenMenuPath);

    public async Task<IReadOnlyList<SoldOutCategoryDto>> KitchenMenu() =>
        (await Http.GetFromJsonAsync<List<SoldOutCategoryDto>>(KitchenMenuPath))!;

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
/// Sets up Restaurants, Tables and Menus directly, quicker than the back office and the Menu editor would; a
/// Menu given here is one Category, "Mains". Each test makes its own Restaurant, so tests don't see each
/// other's data. Its Restaurants have gone live.
/// </summary>
public sealed class Arrange(IServiceProvider services)
{
    public async Task<SeededRestaurant> Restaurant(params (string NameEn, long PricePoisha)[] items)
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

        var category = new Category
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            Name = new StoredText("Mains", "মেইন"),
        };

        var menu = items
            .Select((item, position) => new MenuItem
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = restaurant.Id,
                CategoryId = category.Id,
                Name = new StoredText(item.NameEn, null),
                PricePoisha = item.PricePoisha,
                Position = position,
            })
            .ToList();

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        // The first Owner, as Khaidai Admin creates them, who has chosen their PIN.
        var owner = StaffMember.Add(restaurant.Id, "Karim", Phones.New(), StaffRoles.Owner, now);
        owner.ChoosePin(KhaidaiApp.StaffPin, now);

        // Gone live already, so Guests can open its Tables; RestaurantFromBackOffice makes one that hasn't.
        restaurant.LiveSince = now;

        db.AddRange(restaurant, table, owner);
        if (menu.Count > 0)
        {
            db.Add(category);
            db.AddRange(menu);
        }

        await db.ScopeTo(restaurant.Id);
        await db.SaveChangesAsync();

        return new SeededRestaurant(
            restaurant.Slug,
            table.Key,
            menu.ToDictionary(m => m.Name.En!, m => m.Id),
            owner.Phone);
    }

    public async Task MenuPrice(SeededRestaurant restaurant, string item, long pricePoisha)
    {
        await using var scope = services.CreateAsyncScope();
        var db = await ScopedTo(scope, restaurant);

        await db.MenuItems
            .Where(m => m.Id == restaurant.Items[item])
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.PricePoisha, pricePoisha));
    }

    /// <summary>The app's database, working for <paramref name="restaurant"/> as a request of its own would.</summary>
    private static async Task<KhaidaiDb> ScopedTo(AsyncServiceScope scope, SeededRestaurant restaurant)
    {
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();
        await db.ScopeTo(await db.Restaurants.Where(r => r.Slug == restaurant.Slug).Select(r => r.Id).SingleAsync());

        return db;
    }
}

/// <summary>A Staff member added through the Team screen by their Restaurant's first Owner.</summary>
public sealed record SeededStaff(Guid Id, string Phone, SeededRestaurant Restaurant);

/// <param name="OwnerPhone">The first Owner, who signs in with <see cref="KhaidaiApp.StaffPin"/>.</param>
public sealed record SeededRestaurant(
    string Slug,
    string TableKey,
    IReadOnlyDictionary<string, Guid> Items,
    string OwnerPhone);
