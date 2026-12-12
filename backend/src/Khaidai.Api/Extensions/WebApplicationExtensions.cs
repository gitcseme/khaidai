using Khaidai.Api.Modules;
using Khaidai.Core;
using Khaidai.Core.Admin;
using Khaidai.Core.Data;
using Microsoft.AspNetCore.HttpOverrides;

namespace Khaidai.Api.Extensions;

/// <summary>Startup steps, middleware and endpoints of the HTTP API, kept out of Program.cs.</summary>
public static class WebApplicationExtensions
{
    public const string LiveHubPath = "/hubs/live";

    /// <summary>
    /// Applies pending migrations, adds the first Khaidai Admin and, in Development, seeds the demo Restaurant.
    /// </summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        await CoreServiceCollectionExtensions.MigrateKhaidaiDatabase(app.Configuration);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();

        await AddFirstAdmin(app, scope.ServiceProvider.GetRequiredService<AdminSignIn>());

        if (app.Environment.IsDevelopment())
        {
            await DevSeed.Run(db, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        }
    }

    /// <summary>
    /// The first Khaidai Admin comes from configuration (<c>BootstrapAdmin:Email</c>, <c>:Password</c> and
    /// <c>:TotpSecret</c>, in base32), and only while there is no Khaidai Admin yet. Later Khaidai Admins are
    /// added by a Khaidai Admin.
    /// </summary>
    private static async Task AddFirstAdmin(WebApplication app, AdminSignIn signIn)
    {
        var first = app.Configuration.GetSection("BootstrapAdmin");
        if (first["Email"] is not { Length: > 0 } email)
        {
            return;
        }

        var password = first["Password"];
        if (password is not { Length: >= KhaidaiAdmin.MinimumPasswordLength })
        {
            throw new InvalidOperationException(
                $"BootstrapAdmin:Password needs at least {KhaidaiAdmin.MinimumPasswordLength} characters.");
        }

        var totpSecret = first["TotpSecret"];
        if (totpSecret is null || !Totp.IsWellFormedSecret(totpSecret))
        {
            throw new InvalidOperationException(
                "BootstrapAdmin:TotpSecret needs a base32 key of at least 16 characters.");
        }

        await signIn.AddFirstAdmin(email, password, totpSecret);
    }

    public static WebApplication UseKhaidaiMiddleware(this WebApplication app)
    {
        // The Guest app's server proxies the phones' requests and says where they came from in X-Forwarded-For;
        // only a proxy on this machine is trusted to say so. The spam limits key on that address.
        app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor });
        app.UseGuestDevice();
        app.UseAuthentication();
        app.UseAuthorization();

        return app;
    }

    public static WebApplication MapKhaidaiEndpoints(this WebApplication app)
    {
        app.MapGuestDevice();
        app.MapStaff();
        app.MapTeam();
        app.MapTables();
        app.MapRestaurant();
        app.MapFinder();
        app.MapPlans();
        app.MapAdmin();
        app.MapMenu();
        app.MapMenuEditor();
        app.MapSoldOut();
        app.MapOrdering();
        app.MapAlerts();
        app.MapBill();
        app.MapTableActions();
        app.MapWaiterCalls();
        app.MapTableMessages();
        app.MapMedia();
        app.MapHub<LiveHub>(LiveHubPath);

        return app;
    }
}
