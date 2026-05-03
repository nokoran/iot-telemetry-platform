using IoTPlatform.Shared;
using Npgsql;

namespace IoTPlatform.Persistence;

public sealed class PostgresBulkWriter
{
    private readonly string _connectionString;

    public PostgresBulkWriter(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Postgres")
            ?? configuration["Postgres:ConnectionString"]
            ?? "Host=postgres;Database=iot;Username=iot;Password=iot";
    }

    public async Task WriteBatchAsync(IReadOnlyList<TelemetryMessage> batch, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var tx = await conn.BeginTransactionAsync(ct);

        await UpsertDevicesAsync(conn, batch, ct);

        {
            await using var writer = await conn.BeginBinaryImportAsync(
                "COPY telemetry (device_id, sensor_type, value, ts, received_at) FROM STDIN (FORMAT BINARY)", ct);

            foreach (var msg in batch)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(msg.DeviceId,     NpgsqlTypes.NpgsqlDbType.Text,        ct);
                await writer.WriteAsync(msg.SensorType,   NpgsqlTypes.NpgsqlDbType.Text,        ct);
                await writer.WriteAsync(msg.Value,        NpgsqlTypes.NpgsqlDbType.Double,       ct);
                await writer.WriteAsync(msg.Timestamp,    NpgsqlTypes.NpgsqlDbType.TimestampTz, ct);
                await writer.WriteAsync(msg.ReceivedAt,   NpgsqlTypes.NpgsqlDbType.TimestampTz, ct);
            }

            await writer.CompleteAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    private static async Task UpsertDevicesAsync(NpgsqlConnection conn,
        IReadOnlyList<TelemetryMessage> batch, CancellationToken ct)
    {
        var deviceIds = batch.Select(m => m.DeviceId).Distinct().ToList();
        var now = DateTimeOffset.UtcNow;

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO devices (device_id, first_seen, last_seen)
            SELECT unnest(@ids), @now, @now
            ON CONFLICT (device_id) DO UPDATE SET last_seen = @now";
        cmd.Parameters.AddWithValue("ids", deviceIds.ToArray());
        cmd.Parameters.AddWithValue("now", now);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
