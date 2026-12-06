using Khaidai.Api.Modules;
using Khaidai.Core.Admin;
using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Extensions;

/// <summary>Startup steps, middleware and endpoints of the HTTP API, kept out of Program.cs.</summary>
public static class WebApplicationExtensions
{
    public const string LiveHubPath = "/hubs/live";

    /// <summary>Applies pending migrations and, in Development, seeds the demo Restaurant.</summary>
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();

        await db.Database.MigrateAsync();
        await AddFirstAdmin(app, scope.ServiceProvider.GetRequiredService<AdminSignIn>());

        if (app.Environment.IsDevelopment())
        {
            await DevSeed.Run(db, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        }
    }

    /// <summary>
    /// The first Khaidai Admin comes from configuration (<c>BootstrapAdmin:Email</c>, <c>:Password</c> and
    /// <c>:TotpSecret</c>, in base32), and only while there is no Admin yet. Later Admins are added by an Admin.
    /// </summary>
    private static async Task AddFirstAdmin(WebApplication app, AdminSignIn signIn)
    {
        var first = app.Configuration.GetSection("BootstrapAdmin");
        if (first["Email"] is not { Length: > 0 } email)
        {
            return;
        }

        await signIn.AddFirstAdmin(
            email,
            first["Password"] ?? throw new InvalidOperationException("BootstrapAdmin:Password is not configured."),
            first["TotpSecret"] ?? throw new InvalidOperationException("BootstrapAdmin:TotpSecret is not configured."));
    }

    public static WebApplication UseKhaidaiMiddleware(this WebApplication app)
    {
        app.UseGuestDevice();
        app.UseAuthentication();
        app.UseAuthorization();

        return app;
    }

    public static WebApplication MapKhaidaiEndpoints(this WebApplication app)
    {
        app.MapGuestDevice();
        app.MapStaff();
        app.MapAdmin();
        app.MapMenu();
        app.MapOrdering();
        app.MapHub<LiveHub>(LiveHubPath);

        return app;
    }
}
