using Hangfire;
using Hangfire.PostgreSql;
using Khaidai.Core;
using Khaidai.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddKhaidaiCore(builder.Configuration);

// Hangfire keeps its queue in the Khaidai database, in a schema of its own ("hangfire").
builder.Services.AddHangfire(hangfire => hangfire
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(storage => storage.UseNpgsqlConnection(
        builder.Configuration.GetConnectionString(CoreServiceCollectionExtensions.ConnectionStringName))));

// The shortest schedule is every 15 seconds; checking for due jobs every 5 keeps a run at most that late.
builder.Services.AddHangfireServer(server => server.SchedulePollingInterval = TimeSpan.FromSeconds(5));
builder.Services.AddScoped<ScheduledJobRunner>();

var host = builder.Build();

ScheduledJobRunner.Schedule(host.Services);

host.Run();
