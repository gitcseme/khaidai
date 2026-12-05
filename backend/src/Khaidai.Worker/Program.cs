using Khaidai.Core.Data;
using Khaidai.Worker;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContext<KhaidaiDb>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Khaidai")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<Worker>();

builder.Build().Run();
