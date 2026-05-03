namespace IoTPlatform.Shared;

public static class Topics
{
    public static string TelemetryTopic(string deviceId, string sensorType)
        => $"devices/{deviceId}/telemetry/{sensorType}";

    public static (string DeviceId, string SensorType) ParseTelemetryTopic(string topic)
    {
        var parts = topic.Split('/');
        if (parts.Length == 4 && parts[0] == "devices" && parts[2] == "telemetry")
            return (parts[1], parts[3]);
        return (string.Empty, string.Empty);
    }

    public const string TelemetryExchange = "telemetry.valid";
    public const string PersistQueue = "telemetry.persist";
    public const string AnalyzeQueue = "telemetry.analyze";
    public const string AnomalyExchange = "telemetry.anomalies";
    public const string DeadLetterQueue    = "telemetry.dlq";
    public const string DeadLetterQueueName = "telemetry.dlq.messages";
}
