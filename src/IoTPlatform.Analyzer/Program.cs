using IoTPlatform.Analyzer;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((_, cfg) =>
    cfg.ReadFrom.Configuration(builder.Configuration));

builder.Services.AddSingleton<StreamingDetector>();
builder.Services.AddSingleton<AnomalyRepository>();
builder.Services.AddHostedService<AnalyzerWorker>();

var host = builder.Build();
host.Run();
