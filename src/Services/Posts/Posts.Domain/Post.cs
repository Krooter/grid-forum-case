using Forum.Common.Domain;

namespace Posts.Domain;

/// <summary>
/// A post (spec/features/02-posts.md §1). The author's id and username are copied from the token
/// when the post is created; nothing here points into users-service's data (C-01).
/// </summary>
public sealed class Post : Entity<Guid>, IAggregateRoot
{
    private Post() { } // EF Core

    public Guid AuthorId { get; private set; }
    public string AuthorName { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Content { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>The time of the latest reply; null until the first one. Moved by the database, not here (02 §1, §2).</summary>
    public DateTime? LastReplyAt { get; private set; }

    /// <summary>What the thread list orders by (02 §1).</summary>
    public DateTime LastActivityAt => LastReplyAt ?? CreatedAt;

    /// <param name="now">The time of creation, in UTC. The id starts with it, so ids sort by age.</param>
    public static Post Create(Guid authorId, string authorName, PostText text, DateTime now) => new()
    {
        Id = Guid.CreateVersion7(new DateTimeOffset(now, TimeSpan.Zero)), AuthorId = authorId, AuthorName = authorName,
        Title = text.Title, Content = text.Content, CreatedAt = now, UpdatedAt = now,
    };

    /// <summary>The question the report saga asks about a post (02 §5).</summary>
    public bool IsWrittenBy(Guid userId) => AuthorId == userId;
}
