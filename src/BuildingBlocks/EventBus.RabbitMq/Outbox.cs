using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Forum.EventBus.RabbitMq;

/// <summary>
/// The transactional outbox as the event bus (C-03): publishing adds a row to the service's own
/// context. It reaches the database with the caller's next save, in the caller's transaction, so
/// the state change and the message are stored together or not at all.
/// </summary>
public sealed class OutboxEventBus<TDbContext>(TDbContext db, TimeProvider clock) : IEventBus where TDbContext : DbContext
{
    public void Publish(IMessage message, Guid correlationId) =>
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            MessageId = Guid.CreateVersion7(),
            Type = message.GetType().Name,
            CorrelationId = correlationId,
            Payload = MessageJson.Serialize(message),
            OccurredAt = clock.GetUtcNow().UtcDateTime,
        });
}

/// <summary>
/// Sends the outbox to the broker, in order, and marks each row once the broker has confirmed it.
/// A crash between the publish and the save sends the rows again on the next pass: delivery is
/// at least once, and the consumers' inbox makes that safe.
/// </summary>
public sealed class OutboxPublisher<TDbContext>(
    IDbContextFactory<TDbContext> contexts, IBroker broker, TimeProvider clock, ILogger<OutboxPublisher<TDbContext>> logger)
    : BackgroundService where TDbContext : DbContext
{
    private const int BatchSize = 50;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var sent = await PublishBatchAsync(stoppingToken);
                if (sent < BatchSize) await Task.Delay(IdleDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Outbox publish failed ({Reason}); retrying", exception.Message);
                await Task.Delay(ErrorDelay, stoppingToken);
            }
        }
    }

    private async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var batch = await db.Set<OutboxMessage>()
            .Where(message => message.PublishedAt == null)
            .OrderBy(message => message.Seq)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        if (batch.Count == 0) return 0;

        foreach (var message in batch)
        {
            var occurredAt = new DateTimeOffset(DateTime.SpecifyKind(message.OccurredAt, DateTimeKind.Utc));
            await broker.PublishAsync(new MessageEnvelope(message.MessageId, message.Type, message.CorrelationId, occurredAt, message.Payload), cancellationToken);
            message.PublishedAt = clock.GetUtcNow().UtcDateTime;
        }

        await db.SaveChangesAsync(cancellationToken);
        return batch.Count;
    }
}
