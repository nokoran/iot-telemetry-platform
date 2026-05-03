namespace IoTPlatform.Shared;

public record TelemetryMessage(
    string DeviceId,
    string SensorType,
    double Value,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt
);
