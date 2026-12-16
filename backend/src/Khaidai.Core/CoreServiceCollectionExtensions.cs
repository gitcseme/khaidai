using Khaidai.Core.Admin;
using Khaidai.Core.Billing;
using Khaidai.Core.Data;
using Khaidai.Core.Media;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Planning;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Khaidai.Core;

/// <summary>Registers the domain and data services that both the API and the worker host.</summary>
public static class CoreServiceCollectionExtensions
{
    public const string ConnectionStringName = "Khaidai";

    /// <summary>The database and the clock: everything a process needs to read and write Khaidai data.</summary>
    public static IServiceCollection AddKhaidaiData(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = ConnectionString(configuration);

        // A request's unit of work is the scoped KhaidaiDb, which the factory registers too; the factory makes
        // short-lived ones of their own, such as the one resuming a session before the request is scoped.
        services.AddDbContextFactory<KhaidaiDb>(options => options
            .UseNpgsql(connectionString)
            .AddInterceptors(new RestaurantScopeInterceptor()));

        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    /// <summary>
    /// Applies pending migrations as the database owner, outside the app's role: migrations create the
    /// tables and the row-level security that the app's role then works under.
    /// </summary>
    public static async Task MigrateKhaidaiDatabase(IConfiguration configuration)
    {
        var options = new DbContextOptionsBuilder<KhaidaiDb>().UseNpgsql(ConnectionString(configuration)).Options;
        await using var owner = new KhaidaiDb(options);

        await owner.Database.MigrateAsync();
    }

    private static string ConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionStringName)
        ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

    /// <summary>The data services plus the domain services, such as ordering.</summary>
    public static IServiceCollection AddKhaidaiCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddKhaidaiData(configuration);

        services.AddScoped<RoundSender>();
        services.AddScoped<TableJoining>();
        services.AddScoped<TableOrder>();
        services.AddScoped<TableActions>();
        services.AddScoped<RoundCopying>();
        services.AddScoped<LinesOnMenu>();
        services.AddScoped<KitchenQueue>();
        services.AddScoped<RoundProgress>();
        services.AddScoped<StaffSignIn>();
        services.AddScoped<StaffSessions>();
        services.AddScoped<StaffTeam>();
        services.AddScoped<AdminSignIn>();
        services.AddScoped<AdminSessions>();
        services.AddScoped<AdminAccounts>();
        services.AddScoped<RestaurantOnboarding>();
        services.AddScoped<TableSetup>();
        services.AddScoped<MenuEditor>();
        services.AddScoped<OrderableMenu>();
        services.AddScoped<GuestMenu>();
        services.AddScoped<SoldOutBoard>();
        services.AddScoped<ManagerAlerts>();
        services.AddScoped<RestaurantSettings>();
        services.AddScoped<BillingSettings>();
        services.AddScoped<TableBill>();
        services.AddScoped<BillRequests>();
        services.AddScoped<BillPayments>();
        services.AddScoped<OrdersList>();
        services.AddScoped<WaiterCalls>();
        services.AddScoped<TableMessages>();
        services.AddScoped<BillCorrections>();
        services.AddScoped<MenuPhotos>();
        services.AddScoped<MenuVideos>();
        services.AddScoped<MediaLimits>();
        services.AddScoped<RestaurantOpening>();
        services.AddScoped<Areas>();
        services.AddScoped<RestaurantProfile>();
        services.AddScoped<RestaurantFinder>();
        services.AddScoped<Plans>();
        services.AddScoped<PlanChoosing>();

        services.AddKhaidaiMedia(configuration);

        // What the worker runs on a schedule; tests run them on demand.
        services.AddScoped<IScheduledJob, EscalateLateRounds>();
        services.AddScoped<IScheduledJob, FlagIdleOrders>();
        services.AddScoped<IScheduledJob, EscalateLateWaiterCalls>();
        services.AddScoped<IScheduledJob, MakeMenuPhotoSizes>();
        services.AddScoped<IScheduledJob, MakeMenuVideos>();
        services.AddScoped<IScheduledJob, DeleteMenuVideoOriginals>();
        services.AddScoped<IScheduledJob, DeleteExpiredPlans>();
        services.AddScoped<IScheduledJob, RecalculatePopular>();

        return services;
    }

    /// <summary>
    /// Where uploaded media is kept and served from. Until hosting is decided, that is the local media store, a
    /// folder (<c>Media:LocalRoot</c>) the API and the worker share, and the CDN-style URLs under
    /// <c>Media:BaseUrl</c> (none: relative URLs the API serves). Videos are made with the installed ffmpeg, or with
    /// the one in the Docker image <c>Media:Ffmpeg:DockerImage</c> names.
    /// </summary>
    private static IServiceCollection AddKhaidaiMedia(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IMediaStore>(_ => new LocalMediaStore(
            configuration["Media:LocalRoot"]
            ?? throw new InvalidOperationException("Media:LocalRoot is not configured: the folder media is kept in.")));
        services.AddSingleton<IMediaUrls>(new CdnStyleMediaUrls(configuration["Media:BaseUrl"] ?? ""));
        services.AddSingleton(new Ffmpeg(configuration["Media:Ffmpeg:DockerImage"] is { Length: > 0 } image ? image : null));

        return services;
    }
}
