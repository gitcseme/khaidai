using Khaidai.Api.Modules;
using Khaidai.Core;
using Khaidai.Core.Staff;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Khaidai.Api.Extensions;

/// <summary>Registers the services only the HTTP API needs, on top of the core ones.</summary>
public static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddKhaidaiApi(this IServiceCollection services)
    {
        services.AddSignIn();
        services.AddLiveUpdates();

        return services;
    }

    private static IServiceCollection AddSignIn(this IServiceCollection services)
    {
        services
            .AddAuthentication(StaffAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, StaffAuthentication>(StaffAuthentication.SchemeName, null)
            .AddScheme<AuthenticationSchemeOptions, AdminAuthentication>(AdminAuthentication.SchemeName, null);

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminAuthentication.Policy, policy => policy
                .AddAuthenticationSchemes(AdminAuthentication.SchemeName)
                .RequireAuthenticatedUser());

            // One policy per row of the Role table, named after its permission.
            foreach (var permission in Enum.GetValues<StaffPermission>())
            {
                options.AddPolicy(permission.ToString(), policy => policy
                    .AddAuthenticationSchemes(StaffAuthentication.SchemeName)
                    .RequireRole(StaffRoleNames.Of(StaffPermissions.AllowedRoles(permission))));
            }

            options.AddPolicy(StaffAuthorization.StepUpPolicy, policy => policy
                .AddAuthenticationSchemes(StaffAuthentication.SchemeName)
                .RequireAuthenticatedUser()
                .AddRequirements(new StepUpRequirement()));
        });

        services.AddSingleton<IAuthorizationHandler, StepUpHandler>();

        return services;
    }

    private static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddSingleton<IHappenings, LiveHints>();
        services.AddHostedService<AlertRelay>();

        return services;
    }
}
