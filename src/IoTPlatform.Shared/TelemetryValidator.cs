using System.Text.Json;
using System.Text.Json.Serialization;

namespace IoTPlatform.Shared;

public class TelemetryValidator
{
    private readonly SensorRules _rules;

    public TelemetryValidator(SensorRules rules) => _rules = rules;

    public (ValidationResult Result, TelemetryMessage? Message) Validate(byte[] payload, string topic)
    {
        if (payload.Length > _rules.MaxPayloadBytes)
            return (ValidationResult.RejectedSize, null);

        TelemetryPayload? raw;
        try
        {
            raw = JsonSerializer.Deserialize<TelemetryPayload>(payload, JsonOptions);
        }
        catch
        {
            return (ValidationResult.RejectedFormat, null);
        }

        if (raw is null ||
            string.IsNullOrWhiteSpace(raw.DeviceId) ||
            string.IsNullOrWhiteSpace(raw.SensorType) ||
            raw.Timestamp == default)
            return (ValidationResult.RejectedFormat, null);

        if (_rules.Ranges.TryGetValue(raw.SensorType, out var range))
        {
            if (raw.Value < range.Min || raw.Value > range.Max)
                return (ValidationResult.RejectedRange, null);
        }

        var message = new TelemetryMessage(
            raw.DeviceId,
            raw.SensorType,
            raw.Value,
            raw.Timestamp,
            DateTimeOffset.UtcNow);

        return (ValidationResult.Accepted, message);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record TelemetryPayload(
        string DeviceId,
        string SensorType,
        double Value,
        DateTimeOffset Timestamp
    );
}
