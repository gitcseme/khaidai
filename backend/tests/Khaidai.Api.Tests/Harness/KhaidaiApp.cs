using System.Net.Http.Json;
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

    /// <summary>The first Khaidai Admin, set up from configuration when there is no Khaidai Admin yet.</summary>
    public const string AdminEmail = "admin@khaidai.test";

    public const string AdminPassword = "correct horse battery staple";

    private const string AdminTotpSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));

    /// <summary>The first Khaidai Admin's authenticator app.</summary>
    public Authenticator AdminAuthenticator => new(this, AdminTotpSecret);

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

    /// <summary>A device with a Staff member of the Restaurant signed in, holding <paramref name="roles"/>.</summary>
    public async Task<StaffDevice> SignedInStaff(SeededRestaurant restaurant, params StaffRole[] roles)
    {
        var staff = await Arrange.Staff(restaurant, "Rina", StaffPin, roles);
        var device = NewStaffDevice();

        (await device.SignIn(staff.Phone, StaffPin)).EnsureSuccessStatusCode();

        return device;
    }

    public AdminDevice NewAdminDevice() => new(this);

    /// <summary>
    /// A device with the first Khaidai Admin signed in. The clock moves on half a minute first, because a code
    /// from the authenticator app can be used only once.
    /// </summary>
    public async Task<AdminDevice> SignedInAdmin()
    {
        Clock.Advance(TimeSpan.FromSeconds(30));
        var device = NewAdminDevice();

        (await device.SignIn(AdminEmail, AdminPassword, AdminAuthenticator.Code())).EnsureSuccessStatusCode();

        return device;
    }

    /// <summary>
    /// A new Khaidai Admin, added by the first one, who has set up their password and authenticator. Tests that
    /// guess wrong use one of these, so the first Khaidai Admin is never locked out.
    /// </summary>
    public async Task<SeededAdmin> NewAdmin(string password = "a long enough password")
    {
        var email = $"admin-{Guid.NewGuid():N}@khaidai.test";
        var setupToken = await (await SignedInAdmin()).AddedAdminSetupToken(email);
        var device = NewAdminDevice();

        var setup = (await (await device.OpenSetup(setupToken)).Content.ReadFromJsonAsync<AdminSetupDto>())!;
        var authenticator = Authenticator.Scan(this, setup.TotpUri);
        (await device.FinishSetup(setupToken, password, authenticator.Code())).EnsureSuccessStatusCode();

        Clock.Advance(TimeSpan.FromSeconds(30)); // the code just used can't sign in again

        return new SeededAdmin(email, password, authenticator);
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
        builder.UseSetting("BootstrapAdmin:Email", AdminEmail);
        builder.UseSetting("BootstrapAdmin:Password", AdminPassword);
        builder.UseSetting("BootstrapAdmin:TotpSecret", AdminTotpSecret);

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
