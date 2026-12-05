using Khaidai.Api.Extensions;
using Khaidai.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddKhaidaiCore(builder.Configuration)
    .AddKhaidaiApi();

var app = builder.Build();

await app.PrepareDatabaseAsync();

app.UseKhaidaiMiddleware();
app.MapKhaidaiEndpoints();

app.Run();

public partial class Program;
