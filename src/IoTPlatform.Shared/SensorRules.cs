namespace IoTPlatform.Shared;

public record SensorRange(double Min, double Max);

public class SensorRules
{
    public Dictionary<string, SensorRange> Ranges { get; set; } = new();
    public int MaxPayloadBytes { get; set; } = 4096;
    public int MaxMessagesPerSecondPerDevice { get; set; } = 10;
}
