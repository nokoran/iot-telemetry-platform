using IoTPlatform.Shared;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Server;

namespace IoTPlatform.Ingress;

public sealed class MqttBrokerService : IHostedService
{
    private readonly MqttServer _server;
    private readonly TelemetryValidator _validator;
    private readonly DeviceRateLimiter _rateLimiter;
    private readonly RabbitMqPublisher _publisher;
    private readonly ILogger<MqttBrokerService> _logger;

    public MqttBrokerService(
        IOptions<SensorRules> rules,
        RabbitMqPublisher publisher,
        ILogger<MqttBrokerService> logger,
        IConfiguration configuration)
    {
        _validator = new TelemetryValidator(rules.Value);
        _rateLimiter = new DeviceRateLimiter(rules.Value.MaxMessagesPerSecondPerDevice);
        _publisher = publisher;
        _logger = logger;

        var port = configuration.GetValue("Mqtt:Port", 1883);
        var options = new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointPort(port)
            .Build();

        _server = new MqttFactory().CreateMqttServer(options);
        _server.InterceptingPublishAsync += HandlePublishAsync;
    }

    private async Task HandlePublishAsync(InterceptingPublishEventArgs args)
    {
        var topic = args.ApplicationMessage.Topic;
        var payload = args.ApplicationMessage.PayloadSegment.ToArray();
        var clientId = args.ClientId;

        var (deviceId, _) = Topics.ParseTelemetryTopic(topic);

        if (!string.IsNullOrEmpty(deviceId) && !_rateLimiter.TryAcquire(deviceId))
        {
            _logger.LogDebug("Rate limit exceeded for device {DeviceId}", deviceId);
            IngressMetrics.MessagesReceived.WithLabels("rejected_rate").Inc();
            args.ProcessPublish = false;
            return;
        }

        var (result, message) = _validator.Validate(payload, topic);

        if (result != ValidationResult.Accepted || message is null)
        {
            _logger.LogDebug("Rejected message from {ClientId} on {Topic}: {Result}", clientId, topic, result);
            IngressMetrics.MessagesReceived.WithLabels(result.ToString().ToLower()).Inc();
            args.ProcessPublish = false;
            return;
        }

        try
        {
            await _publisher.PublishAsync(message);
            IngressMetrics.MessagesReceived.WithLabels("accepted").Inc();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish message from {ClientId} to RabbitMQ", clientId);
            args.ProcessPublish = false;
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Starting MQTT broker");
        return _server.StartAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping MQTT broker");
        return _server.StopAsync();
    }
}
