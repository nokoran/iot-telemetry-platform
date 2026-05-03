using System.Text;
using FluentAssertions;
using IoTPlatform.Shared;

namespace IoTPlatform.Shared.Tests;

public class TelemetryValidatorTests
{
    private static TelemetryValidator BuildValidator() => new(new SensorRules
    {
        MaxPayloadBytes = 512,
        MaxMessagesPerSecondPerDevice = 10,
        Ranges = new Dictionary<string, SensorRange>
        {
            ["temp"]     = new(-50, 150),
            ["humidity"] = new(0, 100),
        }
    });

    private static byte[] Json(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void ValidPayload_Accepted()
    {
        var payload = Json("""{"deviceId":"d1","sensorType":"temp","value":22.5,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, msg) = BuildValidator().Validate(payload, "devices/d1/telemetry/temp");

        result.Should().Be(ValidationResult.Accepted);
        msg!.DeviceId.Should().Be("d1");
        msg.Value.Should().Be(22.5);
    }

    [Fact]
    public void OversizedPayload_RejectedSize()
    {
        var huge = new byte[1024];
        var (result, msg) = BuildValidator().Validate(huge, "devices/d1/telemetry/temp");

        result.Should().Be(ValidationResult.RejectedSize);
        msg.Should().BeNull();
    }

    [Fact]
    public void MalformedJson_RejectedFormat()
    {
        var (result, msg) = BuildValidator().Validate(Json("not json at all"), "devices/d1/telemetry/temp");

        result.Should().Be(ValidationResult.RejectedFormat);
        msg.Should().BeNull();
    }

    [Fact]
    public void MissingDeviceId_RejectedFormat()
    {
        var payload = Json("""{"sensorType":"temp","value":22.5,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, _) = BuildValidator().Validate(payload, "devices//telemetry/temp");

        result.Should().Be(ValidationResult.RejectedFormat);
    }

    [Fact]
    public void ValueAboveRange_RejectedRange()
    {
        var payload = Json("""{"deviceId":"d1","sensorType":"temp","value":999.0,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, _) = BuildValidator().Validate(payload, "devices/d1/telemetry/temp");

        result.Should().Be(ValidationResult.RejectedRange);
    }

    [Fact]
    public void ValueBelowRange_RejectedRange()
    {
        var payload = Json("""{"deviceId":"d1","sensorType":"temp","value":-100.0,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, _) = BuildValidator().Validate(payload, "devices/d1/telemetry/temp");

        result.Should().Be(ValidationResult.RejectedRange);
    }

    [Fact]
    public void UnknownSensorType_AcceptedWithoutRangeCheck()
    {
        var payload = Json("""{"deviceId":"d1","sensorType":"pressure","value":9999.0,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, msg) = BuildValidator().Validate(payload, "devices/d1/telemetry/pressure");

        result.Should().Be(ValidationResult.Accepted);
        msg!.SensorType.Should().Be("pressure");
    }

    [Fact]
    public void HumidityAtBoundary_Accepted()
    {
        var payload = Json("""{"deviceId":"d2","sensorType":"humidity","value":0.0,"timestamp":"2026-04-22T10:00:00Z"}""");
        var (result, _) = BuildValidator().Validate(payload, "devices/d2/telemetry/humidity");

        result.Should().Be(ValidationResult.Accepted);
    }
}
