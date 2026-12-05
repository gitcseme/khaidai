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

    /// <summary>A Kitchen screen for one Restaurant: HTTP for state, SignalR for hints.</summary>
    public Task<KitchenScreen> OpenKitchenScreen(string restaurantSlug) => KitchenScreen.Open(this, restaurantSlug);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Khaidai", _postgres.GetConnectionString());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

[CollectionDefinition(nameof(KhaidaiCollection))]
public sealed class KhaidaiCollection : ICollectionFixture<KhaidaiApp>;
