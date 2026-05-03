using IoTPlatform.Ingress;
using IoTPlatform.Shared;
using Prometheus;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) =>
    cfg.ReadFrom.Configuration(ctx.Configuration));

builder.Services.Configure<SensorRules>(
    builder.Configuration.GetSection("SensorRules"));

builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddHostedService<MqttBrokerService>();

var app = builder.Build();

app.MapGet("/healthz", () => Results.Ok(new { status = "healthy" }));
app.MapMetrics("/metrics");

app.Run();
