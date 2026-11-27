using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Forum.EventBus.RabbitMq;

public sealed class MessagingOptions
{
    /// <summary>Off in the service tests: no broker connection, no background workers.</summary>
    public bool Enabled { get; set; } = true;
    public string RabbitMq { get; set; } = "amqp://guest:guest@localhost:5672";
    /// <summary>The service's own queue; set from the service name.</summary>
    public string Queue { get; set; } = "";
}

/// <summary>The broker, as the outbox sees it.</summary>
public interface IBroker
{
    Task PublishAsync(MessageEnvelope envelope, CancellationToken cancellationToken);
}

/// <summary>
/// The RabbitMQ topology (spec/references/11-messages.md §2): one topic exchange for every message,
/// routing key = message type, one durable queue per service bound to the types it handles.
/// </summary>
public static class Topology
{
    public const string Exchange = "forum";
    public const string DeadLetterExchange = "forum.dlx";
    public const string DeadLetterQueue = "forum.dead-letters";
    public const int DeliveryLimit = 5;

    public static async Task DeclareExchangesAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(DeadLetterQueue, DeadLetterExchange, routingKey: "", cancellationToken: ct);
    }

    public static async Task DeclareQueueAsync(IChannel channel, string queue, IEnumerable<string> messageTypes, CancellationToken ct)
    {
        // A quorum queue counts deliveries: after DeliveryLimit failed attempts the broker moves
        // the message to the dead-letter exchange instead of redelivering it forever.
        var arguments = new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-delivery-limit"] = DeliveryLimit,
            ["x-dead-letter-exchange"] = DeadLetterExchange,
        };
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: ct);
        foreach (var type in messageTypes)
            await channel.QueueBindAsync(queue, Exchange, routingKey: type, cancellationToken: ct);
    }
}

/// <summary>One connection per service, opened on first use and retried until the broker answers.</summary>
public sealed class RabbitMqConnection(IOptions<MessagingOptions> options, ILogger<RabbitMqConnection> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true }) return _connection;
        await _gate.WaitAsync(ct);
        try
        {
            while (_connection is not { IsOpen: true })
            {
                try
                {
                    var factory = new ConnectionFactory { Uri = new Uri(options.Value.RabbitMq), AutomaticRecoveryEnabled = true };
                    _connection = await factory.CreateConnectionAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("RabbitMQ isn't reachable yet ({Message}); retrying", ex.Message);
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
            }
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _gate.Dispose();
    }
}

/// <summary>Publishes with publisher confirms: <see cref="PublishAsync"/> returns once the broker has the message on disk.</summary>
public sealed class RabbitMqBroker(RabbitMqConnection connection) : IBroker, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                var rabbit = await connection.GetAsync(cancellationToken);
                _channel = await rabbit.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                    cancellationToken);
                await Topology.DeclareExchangesAsync(_channel, cancellationToken);
            }

            var properties = new BasicProperties
            {
                MessageId = envelope.MessageId.ToString(),
                Type = envelope.Type,
                CorrelationId = envelope.CorrelationId.ToString(),
                Timestamp = new AmqpTimestamp(envelope.OccurredAt.ToUnixTimeSeconds()),
                ContentType = "application/json",
                Persistent = true,
            };
            await _channel.BasicPublishAsync(
                Topology.Exchange, routingKey: envelope.Type, mandatory: false, properties,
                Encoding.UTF8.GetBytes(envelope.Payload), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        _gate.Dispose();
    }
}

/// <summary>
/// Reads the service's queue and hands each message to <see cref="MessageDispatcher"/>.
/// Acks after the handler's transaction commits; a failure puts the message back on the queue.
/// </summary>
public sealed class RabbitMqConsumer(
    RabbitMqConnection connection,
    IMessageDispatcher dispatcher,
    HandlerRegistry registry,
    IOptions<MessagingOptions> options,
    ILogger<RabbitMqConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (registry.MessageTypes.Count == 0) return;

        var rabbit = await connection.GetAsync(stoppingToken);
        await using var channel = await rabbit.CreateChannelAsync(cancellationToken: stoppingToken);
        await Topology.DeclareExchangesAsync(channel, stoppingToken);
        await Topology.DeclareQueueAsync(channel, options.Value.Queue, registry.MessageTypes, stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 16, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var envelope = new MessageEnvelope(
                    Guid.Parse(delivery.BasicProperties.MessageId!),
                    delivery.BasicProperties.Type ?? delivery.RoutingKey,
                    Guid.Parse(delivery.BasicProperties.CorrelationId!),
                    DateTimeOffset.FromUnixTimeSeconds(delivery.BasicProperties.Timestamp.UnixTime),
                    Encoding.UTF8.GetString(delivery.Body.Span));

                var handled = await dispatcher.DispatchAsync(envelope, stoppingToken);
                logger.LogInformation("{Type} for {CorrelationId}: {Outcome}", envelope.Type, envelope.CorrelationId, handled ? "handled" : "skipped (duplicate)");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handling {Type} failed; back to the queue", delivery.RoutingKey);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(options.Value.Queue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Consuming {Queue}: {Types}", options.Value.Queue, string.Join(", ", registry.MessageTypes));
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
