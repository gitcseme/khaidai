using System.Net.Http.Json;
using Khaidai.Core.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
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

    /// <summary>Where the local media store keeps this run's photos; deleted with the app.</summary>
    private readonly string _mediaRoot = Path.Combine(Path.GetTempPath(), $"khaidai-media-{Guid.NewGuid():N}");

    /// <summary>The media store, which a test can make fail.</summary>
    public UnreliableMediaStore MediaStore => (UnreliableMediaStore)Services.GetRequiredService<IMediaStore>();

    /// <summary>The warnings and errors the backend logged.</summary>
    public WarningLog WarningLog { get; } = new();

    /// <summary>The PIN the harness's Staff members choose, unless a test picks its own.</summary>
    public const string StaffPin = "2580";

    /// <summary>The first Khaidai Admin, set up from configuration when there is no Khaidai Admin yet.</summary>
    public const string AdminEmail = "admin@khaidai.test";

    public const string AdminPassword = "correct horse battery staple";

    /// <summary>Where Guests open the Guest app: Table short URLs start with it.</summary>
    public const string GuestAppUrl = "https://khaidai.test";

    private const string AdminTotpSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));

    private static readonly TimeSpan BangladeshOffset = TimeSpan.FromHours(6);

    /// <summary>The calendar day it is now in Bangladesh, by the clock.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().ToOffset(BangladeshOffset).DateTime);

    /// <summary>
    /// Moves the clock on to the next moment the wall clock in Bangladesh (UTC+6, where Restaurants are) says
    /// <paramref name="localTime"/>. Every test shares the clock, so a test that cares what time of day it is sets it.
    /// </summary>
    public void MoveClockTo(TimeOnly localTime)
    {
        var now = Clock.GetUtcNow().ToOffset(BangladeshOffset);
        var next = new DateTimeOffset(now.Date + localTime.ToTimeSpan(), now.Offset);

        Clock.Advance((next > now ? next : next.AddDays(1)) - now);
    }

    /// <summary>The first Khaidai Admin's authenticator app.</summary>
    public Authenticator AdminAuthenticator => new(this, AdminTotpSecret);

    public Arrange Arrange => new(Services);

    public Schema Schema => new(Services, _postgres.GetConnectionString());

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _ = Server; // start the host now, which applies migrations
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();

        if (Directory.Exists(_mediaRoot))
        {
            Directory.Delete(_mediaRoot, recursive: true);
        }
    }

    /// <summary>A Guest's phone: its own cookie jar, so it keeps its device token.</summary>
    public GuestPhone NewGuestPhone() =>
        new(CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }));

    /// <summary>
    /// A Guest's phone that has joined the Restaurant's Table: its Guest entered the Table Code a Staff member told
    /// them, picking <paramref name="name"/> to show the others at the Table.
    /// </summary>
    public async Task<GuestPhone> SeatedGuestPhone(SeededRestaurant restaurant, string name = "Asha")
    {
        var phone = NewGuestPhone();
        (await phone.EnterTableCode(restaurant.TableKey, await TableCode(restaurant), name)).EnsureSuccessStatusCode();

        return phone;
    }

    /// <summary>The Table's current Table Code, as Staff read it on the Tables screen.</summary>
    public async Task<string> TableCode(SeededRestaurant restaurant) =>
        (await (await SignedInOwner(restaurant)).Tables()).Single(t => t.Key == restaurant.TableKey).Code;

    /// <summary>A Restaurant device running the Staff app, nobody signed in yet.</summary>
    public StaffDevice NewStaffDevice() => new(this);

    /// <summary>
    /// A device with a Staff member of the Restaurant signed in, holding <paramref name="roles"/>. Asked for an
    /// Owner alone, it is the Restaurant's first Owner, so the Restaurant still has just the one.
    /// </summary>
    public async Task<StaffDevice> SignedInStaff(SeededRestaurant restaurant, params StaffRole[] roles)
    {
        if (roles is [StaffRole.Owner])
        {
            return await SignedInOwner(restaurant);
        }

        var staff = await Staff(restaurant, "Rina", StaffPin, roles);
        var device = NewStaffDevice();

        (await device.SignIn(staff.Phone, StaffPin)).EnsureSuccessStatusCode();

        return device;
    }

    /// <summary>A Staff member added on the Team screen, who has chosen <paramref name="pin"/>.</summary>
    public async Task<SeededStaff> Staff(SeededRestaurant restaurant, string name, string pin, params StaffRole[] roles)
    {
        var staff = await NewStaff(restaurant, name, roles);
        (await NewStaffDevice().ChoosePin(staff.Phone, pin)).EnsureSuccessStatusCode();

        return staff;
    }

    /// <summary>A Staff member just added on the Team screen, who hasn't chosen a PIN yet.</summary>
    public async Task<SeededStaff> NewStaff(SeededRestaurant restaurant, string name, params StaffRole[] roles)
    {
        var phone = Phones.New();
        var member = await (await SignedInOwner(restaurant)).AddedStaff(name, phone, roles);

        return new SeededStaff(member.Id, member.Phone, restaurant);
    }

    /// <summary>The Restaurant's first Owner clears a Staff member's PIN on the Team screen.</summary>
    public async Task ClearPin(SeededStaff staff) =>
        (await (await SignedInOwner(staff.Restaurant)).ClearPin(staff.Id)).EnsureSuccessStatusCode();

    private async Task<StaffDevice> SignedInOwner(SeededRestaurant restaurant)
    {
        var device = NewStaffDevice();
        (await device.SignIn(restaurant.OwnerPhone, StaffPin)).EnsureSuccessStatusCode();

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
        builder.UseSetting("GuestApp:BaseUrl", GuestAppUrl);
        builder.UseSetting("BootstrapAdmin:Email", AdminEmail);
        builder.UseSetting("BootstrapAdmin:Password", AdminPassword);
        builder.UseSetting("BootstrapAdmin:TotpSecret", AdminTotpSecret);
        builder.UseSetting("Media:LocalRoot", _mediaRoot);
        builder.UseSetting("Media:Ffmpeg:DockerImage", Videos.FfmpegImage);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ILoggerProvider>(WarningLog);

            // The backend's own store, wrapped.
            var store = services.Single(s => s.ServiceType == typeof(IMediaStore));
            services.Replace(ServiceDescriptor.Singleton<IMediaStore>(provider =>
                new UnreliableMediaStore((IMediaStore)store.ImplementationFactory!(provider))));
            services.AddSingleton<IStartupFilter, SensitiveActionProbe>();
        });
    }
}

[CollectionDefinition(nameof(KhaidaiCollection))]
public sealed class KhaidaiCollection : ICollectionFixture<KhaidaiApp>;
