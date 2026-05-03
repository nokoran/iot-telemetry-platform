using Dapper;
using Npgsql;

namespace IoTPlatform.Api;

public sealed class TelemetryQueries
{
    private readonly string _connectionString;

    public TelemetryQueries(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Postgres")
            ?? "Host=postgres;Database=iot;Username=iot;Password=iot";
    }

    private NpgsqlConnection Open() => new(_connectionString);

    public async Task<IEnumerable<DeviceDto>> GetDevicesAsync()
    {
        using var conn = Open();
        return await conn.QueryAsync<DeviceDto>(
            "SELECT device_id AS \"DeviceId\", first_seen AS \"FirstSeen\", last_seen AS \"LastSeen\" FROM devices ORDER BY last_seen DESC");
    }

    public async Task<IEnumerable<TelemetryDto>> GetTelemetryAsync(
        string deviceId, string? sensorType, DateTimeOffset from, DateTimeOffset to, int limit)
    {
        using var conn = Open();
        var sql = sensorType is null
            ? @"SELECT device_id AS ""DeviceId"", sensor_type AS ""SensorType"", value AS ""Value"", ts AS ""Ts""
                FROM telemetry
                WHERE device_id = @deviceId AND ts BETWEEN @from AND @to
                ORDER BY ts DESC LIMIT @limit"
            : @"SELECT device_id AS ""DeviceId"", sensor_type AS ""SensorType"", value AS ""Value"", ts AS ""Ts""
                FROM telemetry
                WHERE device_id = @deviceId AND sensor_type = @sensorType AND ts BETWEEN @from AND @to
                ORDER BY ts DESC LIMIT @limit";

        return await conn.QueryAsync<TelemetryDto>(sql,
            new { deviceId, sensorType, from, to, limit });
    }

    public async Task<IEnumerable<AnomalyDto>> GetAnomaliesAsync(
        string deviceId, DateTimeOffset from, DateTimeOffset to)
    {
        using var conn = Open();
        return await conn.QueryAsync<AnomalyDto>(
            @"SELECT device_id AS ""DeviceId"", sensor_type AS ""SensorType"", value AS ""Value"", ts AS ""Ts"", 
                     anomaly_kind AS ""AnomalyKind"", details AS ""Details"", detected_at AS ""DetectedAt""
              FROM anomalies
              WHERE device_id = @deviceId AND ts BETWEEN @from AND @to
              ORDER BY detected_at DESC",
            new { deviceId, from, to });
    }

    public async Task<ThroughputDto> GetThroughputAsync()
    {
        using var conn = Open();
        var row = await conn.QuerySingleAsync<(long total, long last5min)>(
            @"SELECT
                (SELECT count(*) FROM telemetry) AS total,
                (SELECT count(*) FROM telemetry WHERE received_at > now() - interval '5 minutes') AS last5min");
        return new ThroughputDto(row.total, row.last5min);
    }
}

public record DeviceDto(string DeviceId, DateTime FirstSeen, DateTime LastSeen);
public record TelemetryDto(string DeviceId, string SensorType, double Value, DateTime Ts);
public record AnomalyDto(string DeviceId, string SensorType, double Value,
    DateTime Ts, string AnomalyKind, string Details, DateTime DetectedAt);
public record ThroughputDto(long TotalRows, long Last5MinRows);
