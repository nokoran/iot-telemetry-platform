using IoTPlatform.Api;
using Prometheus;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) =>
    cfg.ReadFrom.Configuration(ctx.Configuration));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<TelemetryQueries>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.MapMetrics("/metrics");
app.MapGet("/healthz", () => Results.Ok(new { status = "healthy" }));

app.MapGet("/api/devices", async (TelemetryQueries q) =>
    Results.Ok(await q.GetDevicesAsync()))
    .WithName("GetDevices").WithOpenApi();

app.MapGet("/api/devices/{id}/telemetry", async (
    string id, TelemetryQueries q,
    string? sensor,
    DateTimeOffset? from,
    DateTimeOffset? to,
    int limit = 1000) =>
{
    var f = from ?? DateTimeOffset.UtcNow.AddDays(-1);
    var t = to   ?? DateTimeOffset.UtcNow;
    return Results.Ok(await q.GetTelemetryAsync(id, sensor, f, t, Math.Clamp(limit, 1, 10_000)));
}).WithName("GetTelemetry").WithOpenApi();

app.MapGet("/api/devices/{id}/anomalies", async (
    string id, TelemetryQueries q,
    DateTimeOffset? from,
    DateTimeOffset? to) =>
{
    var f = from ?? DateTimeOffset.UtcNow.AddDays(-7);
    var t = to   ?? DateTimeOffset.UtcNow;
    return Results.Ok(await q.GetAnomaliesAsync(id, f, t));
}).WithName("GetAnomalies").WithOpenApi();

app.MapGet("/api/stats/throughput", async (TelemetryQueries q) =>
    Results.Ok(await q.GetThroughputAsync()))
    .WithName("GetThroughput").WithOpenApi();

app.Run();
