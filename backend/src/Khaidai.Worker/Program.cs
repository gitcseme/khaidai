using Khaidai.Core;
using Khaidai.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddKhaidaiData(builder.Configuration)
    .AddHostedService<Worker>();

builder.Build().Run();
