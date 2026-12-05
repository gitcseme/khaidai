using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace Khaidai.Api.Tests.Harness;

/// <summary>
/// The whole backend hosted in-process against a real Postgres in a container,
/// with one controllable clock. Tests talk to it only through its public HTTP API and SignalR hub.
/// </summary>
public sealed class KhaidaiApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    /// <summary>The PIN the harness's Staff members choose, unless a test picks its own.</summary>
    public const string StaffPin = "2580";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));

    public Arrange Arrange => new(Services);

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _ = Server; // start the host now, which applies migrations
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <summary>A Guest's phone: its own cookie jar, so it keeps its device token.</summary>
    public GuestPhone NewGuestPhone() =>
        new(CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }));

    /// <summary>A Restaurant device running the Staff app, nobody signed in yet.</summary>
    public StaffDevice NewStaffDevice() => new(this);

    /// <summary>A device with a Staff member of <paramref name="restaurant"/> holding <paramref name="roles"/> signed in.</summary>
    public async Task<StaffDevice> SignedInStaff(SeededRestaurant restaurant, params StaffRole[] roles)
    {
        var staff = await Arrange.Staff(restaurant, "Rina", StaffPin, roles);
        var device = NewStaffDevice();

        (await device.SignIn(staff.Phone, StaffPin)).EnsureSuccessStatusCode();

        return device;
    }

    /// <summary>The Kitchen screen on a device: HTTP for state, SignalR for hints.</summary>
    public Task<KitchenScreen> OpenKitchenScreen(StaffDevice device) => KitchenScreen.Open(this, device);

    /// <summary>A Kitchen screen for one Restaurant, with a Kitchen Staff member signed in.</summary>
    public async Task<KitchenScreen> OpenKitchenScreen(SeededRestaurant restaurant) =>
        await OpenKitchenScreen(await SignedInStaff(restaurant, StaffRole.Kitchen));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Khaidai", _postgres.GetConnectionString());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, SensitiveActionProbe>();
        });
    }
}

[CollectionDefinition(nameof(KhaidaiCollection))]
public sealed class KhaidaiCollection : ICollectionFixture<KhaidaiApp>;
