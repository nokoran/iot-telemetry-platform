using IoTPlatform.Persistence;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((_, cfg) =>
    cfg.ReadFrom.Configuration(builder.Configuration));

builder.Services.AddSingleton<PostgresBulkWriter>();
builder.Services.AddHostedService<BatchingConsumer>();

var host = builder.Build();
host.Run();
