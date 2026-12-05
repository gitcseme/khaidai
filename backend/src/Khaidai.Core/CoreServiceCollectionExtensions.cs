using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;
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
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.AddDbContext<KhaidaiDb>(options => options.UseNpgsql(connectionString));
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    /// <summary>The data services plus the domain services, such as ordering.</summary>
    public static IServiceCollection AddKhaidaiCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddKhaidaiData(configuration);

        services.AddScoped<RoundSender>();
        services.AddScoped<KitchenQueue>();
        services.AddScoped<StaffSignIn>();
        services.AddScoped<StaffSessions>();

        return services;
    }
}
