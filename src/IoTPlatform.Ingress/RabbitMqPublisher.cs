using System.Text.Json;
using System.Threading.Channels;
using IoTPlatform.Shared;
using RabbitMQ.Client;

namespace IoTPlatform.Ingress;

public sealed class RabbitMqPublisher : IDisposable
{
    private readonly IConnection _connection;
    private readonly Channel<IModel> _channelPool;
    private const int PoolSize = 100;

    public RabbitMqPublisher(IConfiguration configuration)
    {
        var uri = configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@localhost:5672/";
        var factory = new ConnectionFactory { Uri = new Uri(uri) };
        _connection = factory.CreateConnection("ingress");

        using var initChannel = _connection.CreateModel();
        initChannel.ExchangeDeclare(Topics.TelemetryExchange, ExchangeType.Topic, durable: true);
        initChannel.QueueDeclare(Topics.PersistQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object> { ["x-dead-letter-exchange"] = Topics.DeadLetterQueue });
        initChannel.QueueDeclare(Topics.AnalyzeQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object> { ["x-dead-letter-exchange"] = Topics.DeadLetterQueue });
        initChannel.QueueBind(Topics.PersistQueue, Topics.TelemetryExchange, "#");
        initChannel.QueueBind(Topics.AnalyzeQueue, Topics.TelemetryExchange, "#");
        initChannel.ExchangeDeclare(Topics.DeadLetterQueue, ExchangeType.Fanout, durable: true);
        initChannel.QueueDeclare(Topics.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false);
        initChannel.QueueBind(Topics.DeadLetterQueueName, Topics.DeadLetterQueue, "");

        _channelPool = System.Threading.Channels.Channel.CreateBounded<IModel>(PoolSize);
        for (int i = 0; i < PoolSize; i++)
        {
            var ch = _connection.CreateModel();
            _channelPool.Writer.TryWrite(ch);
        }
    }

    public async Task PublishAsync(TelemetryMessage message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var routingKey = $"{message.SensorType}.{message.DeviceId}";

        var channel = await _channelPool.Reader.ReadAsync();
        try
        {
            var props = channel.CreateBasicProperties();
            props.Persistent = true;
            channel.BasicPublish(Topics.TelemetryExchange, routingKey, props, body);
        }
        finally
        {
            _channelPool.Writer.TryWrite(channel);
        }
    }

    public void Dispose()
    {
        _channelPool.Writer.Complete();
        while (_channelPool.Reader.TryRead(out var channel))
        {
            channel.Dispose();
        }
        _connection.Dispose();
    }
}
