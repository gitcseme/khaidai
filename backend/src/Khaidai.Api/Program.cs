using Khaidai.Api.Extensions;
using Khaidai.Core;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    // A second checkout's own ports and database, from the repo's .env.local (see README).
    builder.Configuration.AddInMemoryCollection(
        LocalCheckout.Settings(builder.Configuration, builder.Environment.ContentRootPath));
    if (builder.Configuration["urls"] is { } urls)
    {
        builder.WebHost.UseUrls(urls);
    }
}

builder.Services
    .AddKhaidaiCore(builder.Configuration)
    .AddKhaidaiApi();

var app = builder.Build();

await app.PrepareDatabaseAsync();

app.UseKhaidaiMiddleware();
app.MapKhaidaiEndpoints();

app.Run();

public partial class Program;
