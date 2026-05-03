using IoTPlatform.Shared;
using Npgsql;
using NpgsqlTypes;

namespace IoTPlatform.Analyzer;

public sealed class AnomalyRepository
{
    private readonly string _connectionString;

    public AnomalyRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Postgres")
            ?? "Host=postgres;Database=iot;Username=iot;Password=iot";
    }

    public async Task WriteBatchAsync(IReadOnlyList<AnomalyRecord> records, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var writer = await conn.BeginBinaryImportAsync(
            "COPY anomalies (device_id, sensor_type, value, ts, anomaly_kind, details, detected_at) FROM STDIN (FORMAT BINARY)", ct);

        foreach (var r in records)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(r.DeviceId,    NpgsqlDbType.Text,        ct);
            await writer.WriteAsync(r.SensorType,  NpgsqlDbType.Text,        ct);
            await writer.WriteAsync(r.Value,       NpgsqlDbType.Double,       ct);
            await writer.WriteAsync(r.Timestamp,   NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(r.Kind,        NpgsqlDbType.Text,        ct);
            await writer.WriteAsync(r.Details,     NpgsqlDbType.Jsonb,       ct);
            await writer.WriteAsync(r.DetectedAt,  NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }
}

public record AnomalyRecord(
    string DeviceId,
    string SensorType,
    double Value,
    DateTimeOffset Timestamp,
    string Kind,
    string Details,
    DateTimeOffset DetectedAt
);
