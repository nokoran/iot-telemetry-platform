using System.Text.Json;
using IoTPlatform.Shared;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace IoTPlatform.Persistence;

public sealed class BatchingConsumer : BackgroundService
{
    private const int BatchSize = 500;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(200);
    private const int MaxRetries = 3;

    private readonly PostgresBulkWriter _writer;
    private readonly IConfiguration _configuration;
    private readonly ILogger<BatchingConsumer> _logger;

    public BatchingConsumer(
        PostgresBulkWriter writer,
        IConfiguration configuration,
        ILogger<BatchingConsumer> logger)
    {
        _writer = writer;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var uri = _configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@rabbitmq:5672/";
        var factory = new ConnectionFactory { Uri = new Uri(uri) };

        using var connection = factory.CreateConnection("persistence");
        using var channel = connection.CreateModel();

        channel.BasicQos(prefetchSize: 0, prefetchCount: (ushort)BatchSize, global: false);

        var batch = new List<(ulong Tag, TelemetryMessage Message)>(BatchSize);
        var flushTimer = new PeriodicTimer(FlushInterval);

        var consumer = new EventingBasicConsumer(channel);
        var messageQueue = new System.Collections.Concurrent.ConcurrentQueue<(ulong, TelemetryMessage)>();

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
                channel.BasicNack(ea.DeliveryTag, multiple: false, requeue: false);
            }
        };

        channel.BasicConsume(Topics.PersistQueue, autoAck: false, consumer);
        _logger.LogInformation("Persistence consumer started on queue {Queue}", Topics.PersistQueue);

        while (!stoppingToken.IsCancellationRequested)
        {
            while (messageQueue.TryDequeue(out var item))
            {
                batch.Add(item);
                if (batch.Count >= BatchSize)
                    await FlushAsync(channel, batch, stoppingToken);
            }

            if (await flushTimer.WaitForNextTickAsync(stoppingToken) && batch.Count > 0)
                await FlushAsync(channel, batch, stoppingToken);
        }

        if (batch.Count > 0)
            await FlushAsync(channel, batch, CancellationToken.None);
    }

    private async Task FlushAsync(IModel channel,
        List<(ulong Tag, TelemetryMessage Message)> batch,
        CancellationToken ct)
    {
        var messages = batch.Select(b => b.Message).ToList();
        var tags = batch.Select(b => b.Tag).ToList();
        batch.Clear();

        for (var attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                await _writer.WriteBatchAsync(messages, ct);
                foreach (var tag in tags)
                    channel.BasicAck(tag, multiple: false);
                _logger.LogDebug("Persisted batch of {Count} messages", messages.Count);
                return;
            }
            catch (Exception ex) when (attempt < MaxRetries)
            {
                _logger.LogWarning(ex, "Write failed (attempt {Attempt}), retrying", attempt);
                await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Write failed after {MaxRetries} attempts, sending to DLQ", MaxRetries);
                foreach (var tag in tags)
                    channel.BasicNack(tag, multiple: false, requeue: false);
            }
        }
    }
}
