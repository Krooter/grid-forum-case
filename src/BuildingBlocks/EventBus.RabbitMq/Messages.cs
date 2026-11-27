using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Forum.EventBus.RabbitMq;

/// <summary>A message as it sits in the outbox and travels over the broker.</summary>
/// <param name="MessageId">Unique per message; the inbox uses it to drop a second delivery.</param>
/// <param name="Type">The contract's type name; also the routing key.</param>
public sealed record MessageEnvelope(Guid MessageId, string Type, Guid CorrelationId, DateTimeOffset OccurredAt, string Payload);

public static class MessageJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(IMessage message) => JsonSerializer.Serialize(message, message.GetType(), Options);

    public static IMessage Deserialize(string payload, Type type) =>
        (IMessage)(JsonSerializer.Deserialize(payload, type, Options)
                   ?? throw new InvalidOperationException($"Empty payload for {type.Name}"));
}

/// <summary>
/// A row of the transactional outbox: a message written in the same transaction as the state
/// change that causes it, and published to the broker afterwards (spec/references/11-messages.md §3).
/// </summary>
public sealed class OutboxMessage
{
    public long Seq { get; private set; }
    public Guid MessageId { get; init; }
    public string Type { get; init; } = "";
    public Guid CorrelationId { get; init; }
    public string Payload { get; init; } = "";
    public DateTime OccurredAt { get; init; }
    public DateTime? PublishedAt { get; set; }
}

/// <summary>A row of the inbox: the id of a message already handled, written in the handler's transaction.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; init; }
    public string Type { get; init; } = "";
    public DateTime ReceivedAt { get; init; }
}

public static class EventBusModel
{
    /// <summary>Adds the outbox and inbox tables to a service's own EF model; each service keeps them in its own database.</summary>
    public static ModelBuilder AddEventBusTables(this ModelBuilder model)
    {
        model.Entity<OutboxMessage>(outbox =>
        {
            outbox.ToTable("outbox_messages");
            outbox.HasKey(m => m.Seq);
            outbox.Property(m => m.Seq).UseIdentityByDefaultColumn();
            outbox.HasIndex(m => m.MessageId).IsUnique();
            outbox.Property(m => m.Payload).HasColumnType("jsonb");
            // What the publisher reads: the unsent rows, in order.
            outbox.HasIndex(m => m.Seq).HasFilter("published_at IS NULL").HasDatabaseName("ix_outbox_unpublished");
        });
        model.Entity<InboxMessage>(inbox =>
        {
            inbox.ToTable("inbox_messages");
            inbox.HasKey(m => m.MessageId);
        });
        return model;
    }
}
