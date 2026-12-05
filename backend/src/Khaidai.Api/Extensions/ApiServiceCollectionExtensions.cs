using Khaidai.Api.Modules;

namespace Khaidai.Api.Extensions;

/// <summary>Registers the services only the HTTP API needs, on top of the core ones.</summary>
public static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddKhaidaiApi(this IServiceCollection services)
    {
        services.AddLiveUpdates();

        return services;
    }

    private static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddSingleton<LiveHints>();

        return services;
    }
}
