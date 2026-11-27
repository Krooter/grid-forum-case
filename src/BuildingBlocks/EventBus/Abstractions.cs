namespace Forum.EventBus;

/// <summary>Marker for everything that travels over the broker (spec/references/11-messages.md).</summary>
public interface IMessage;

/// <summary>
/// The way out for a message. Publishing adds it to the service's outbox; it is saved with the
/// caller's other changes, in the same transaction, and sent to the broker afterwards (C-03).
/// </summary>
public interface IEventBus
{
    /// <param name="correlationId">The report the message belongs to, or the entity it is about.</param>
    void Publish(IMessage message, Guid correlationId);
}

/// <summary>What a handler knows about the delivery it is handling.</summary>
public sealed record MessageContext(Guid MessageId, Guid CorrelationId, DateTimeOffset OccurredAt);

/// <summary>
/// Handles one message type. It runs inside the transaction that holds the message's inbox row:
/// what it changes and what it publishes commit with that row or not at all. A handler doesn't
/// commit; it may save, to see its own changes in a later query.
/// </summary>
public interface IMessageHandler<in TMessage> where TMessage : IMessage
{
    Task HandleAsync(TMessage message, MessageContext context, CancellationToken cancellationToken);
}
