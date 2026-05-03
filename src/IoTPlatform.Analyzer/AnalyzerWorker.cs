using System.Text.Json;
using IoTPlatform.Shared;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace IoTPlatform.Analyzer;

public sealed class AnalyzerWorker : BackgroundService
{
    private const int FlushBatchSize = 50;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(500);

    private readonly StreamingDetector _detector;
    private readonly AnomalyRepository _repository;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AnalyzerWorker> _logger;

    public AnalyzerWorker(
        StreamingDetector detector,
        AnomalyRepository repository,
        IConfiguration configuration,
        ILogger<AnalyzerWorker> logger)
    {
        _detector = detector;
        _repository = repository;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var uri = _configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@rabbitmq:5672/";
        var factory = new ConnectionFactory { Uri = new Uri(uri) };

        using var connection = factory.CreateConnection("analyzer");
        using var channel = connection.CreateModel();
        channel.BasicQos(prefetchSize: 0, prefetchCount: (ushort)FlushBatchSize, global: false);

        var pendingAnomalies = new List<AnomalyRecord>(FlushBatchSize);
        var flushTimer = new PeriodicTimer(FlushInterval);
        var messageQueue = new System.Collections.Concurrent.ConcurrentQueue<(ulong Tag, TelemetryMessage Message)>();

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += (_, ea) =>
        {
            try
            {
                var msg = JsonSerializer.Deserialize<TelemetryMessage>(ea.Body.Span);
                if (msg is not null)
                    messageQueue.Enqueue((ea.DeliveryTag, msg));
            }
            catch
            {
                channel.BasicAck(ea.DeliveryTag, multiple: false);
            }
        };

        channel.BasicConsume(Topics.AnalyzeQueue, autoAck: false, consumer);
        _logger.LogInformation("Analyzer worker started on queue {Queue}", Topics.AnalyzeQueue);

        while (!stoppingToken.IsCancellationRequested)
        {
            while (messageQueue.TryDequeue(out var item))
            {
                var (tag, msg) = item;
                channel.BasicAck(tag, multiple: false);

                if (_detector.IsAnomaly(msg.DeviceId, msg.SensorType, msg.Value))
                {
                    pendingAnomalies.Add(new AnomalyRecord(
                        msg.DeviceId, msg.SensorType, msg.Value, msg.Timestamp,
                        "zscore", $"{{\"value\":{msg.Value}}}", DateTimeOffset.UtcNow));

                    _logger.LogInformation(
                        "Anomaly detected: device={DeviceId} sensor={SensorType} value={Value}",
                        msg.DeviceId, msg.SensorType, msg.Value);
                }

                if (pendingAnomalies.Count >= FlushBatchSize)
                    await FlushAnomaliesAsync(pendingAnomalies, stoppingToken);
            }

            if (await flushTimer.WaitForNextTickAsync(stoppingToken) && pendingAnomalies.Count > 0)
                await FlushAnomaliesAsync(pendingAnomalies, stoppingToken);
        }
    }

    private async Task FlushAnomaliesAsync(List<AnomalyRecord> records, CancellationToken ct)
    {
        try
        {
            await _repository.WriteBatchAsync(records, ct);
            _logger.LogDebug("Wrote {Count} anomalies", records.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write anomalies batch");
        }
        finally
        {
            records.Clear();
        }
    }
}
