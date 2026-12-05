using Khaidai.Api.Modules;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Infrastructure
builder.Services.AddDbContext<KhaidaiDb>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Khaidai")));
builder.Services.AddSingleton(TimeProvider.System);

// Ordering
builder.Services.AddScoped<RoundSender>();
builder.Services.AddScoped<KitchenQueue>();

// Live updates
builder.Services.AddSignalR();
builder.Services.AddSingleton<LiveHints>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KhaidaiDb>();
    await db.Database.MigrateAsync();

    if (app.Environment.IsDevelopment())
    {
        await DevSeed.Run(db);
    }
}

app.UseGuestDevice();

app.MapGuestDevice();
app.MapMenu();
app.MapOrdering();
app.MapHub<LiveHub>("/hubs/live");

app.Run();

public partial class Program;
