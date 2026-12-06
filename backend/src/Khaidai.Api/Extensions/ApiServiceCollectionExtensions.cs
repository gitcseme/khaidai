using Khaidai.Api.Modules;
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
            .AddAuthentication(StaffAuthentication.Scheme)
            .AddScheme<AuthenticationSchemeOptions, StaffAuthentication>(StaffAuthentication.Scheme, null)
            .AddScheme<AuthenticationSchemeOptions, AdminAuthentication>(AdminAuthentication.Scheme, null);

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminAuthentication.Policy, policy => policy
                .AddAuthenticationSchemes(AdminAuthentication.Scheme)
                .RequireAuthenticatedUser());

            // One policy per row of the Role table, named after its permission.
            foreach (var permission in Enum.GetValues<StaffPermission>())
            {
                options.AddPolicy(permission.ToString(), policy => policy
                    .AddAuthenticationSchemes(StaffAuthentication.Scheme)
                    .RequireRole(StaffClaims.RoleNames(StaffPermissions.AllowedRoles(permission))));
            }

            options.AddPolicy(StaffAuthorization.StepUpPolicy, policy => policy
                .AddAuthenticationSchemes(StaffAuthentication.Scheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new StepUpRequirement()));
        });

        services.AddSingleton<IAuthorizationHandler, StepUpHandler>();

        return services;
    }

    private static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddSingleton<LiveHints>();

        return services;
    }
}
