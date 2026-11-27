using Forum.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Forum.EventBus.RabbitMq;

public interface IMessageDispatcher
{
    /// <returns><c>false</c> when the message was skipped: handled before, or not a type this service handles.</returns>
    Task<bool> DispatchAsync(MessageEnvelope envelope, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs the handler of a delivered message exactly once per message id (the idempotent consumer).
/// The broker delivers at least once, so the same message can arrive twice: after a redelivery,
/// or when the outbox published it and stopped before marking it sent.
/// </summary>
public sealed class MessageDispatcher<TDbContext>(IServiceScopeFactory scopes, HandlerRegistry registry, TimeProvider clock, ILogger<MessageDispatcher<TDbContext>> logger)
    : IMessageDispatcher where TDbContext : DbContext
{
    public async Task<bool> DispatchAsync(MessageEnvelope envelope, CancellationToken cancellationToken = default)
    {
        if (!registry.TryGet(envelope.Type, out var route)) return false;

        // One scope per message: the handler, its repositories and the event bus share this context.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        using var logScope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = envelope.CorrelationId, ["MessageType"] = envelope.Type });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // The primary key decides. A second delivery of the same id waits for the first
        // transaction to end and is then refused by the index (D-22).
        db.Set<InboxMessage>().Add(new InboxMessage { MessageId = envelope.MessageId, Type = envelope.Type, ReceivedAt = clock.GetUtcNow().UtcDateTime });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, out _))
        {
            return false; // handled before; disposing the transaction rolls it back
        }

        var message = MessageJson.Deserialize(envelope.Payload, route.MessageType);
        var context = new MessageContext(envelope.MessageId, envelope.CorrelationId, envelope.OccurredAt);
        await route.Invoke(scope.ServiceProvider, message, context, cancellationToken);

        // Inbox row, state change and outgoing messages commit together.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
