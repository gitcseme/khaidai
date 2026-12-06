using Khaidai.Api.Modules;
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

        if (app.Environment.IsDevelopment())
        {
            await DevSeed.Run(db, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        }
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
        app.MapMenu();
        app.MapOrdering();
        app.MapHub<LiveHub>(LiveHubPath);

        return app;
    }
}
