using Forum.Common.Domain;

namespace Posts.Domain;

/// <summary>
/// A reply to a post (spec/features/02-posts.md §2, D-24). It answers a post, never another reply.
/// The author's id and username are copied from the token, as for a post.
/// </summary>
public sealed class Reply : Entity<Guid>, IAggregateRoot
{
    private Reply() { } // EF Core

    public Guid PostId { get; private set; }
    public Guid AuthorId { get; private set; }
    public string AuthorName { get; private set; } = "";
    public string Content { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <param name="now">The time of creation, in UTC. The id starts with it, so ids sort by age.</param>
    public static Reply Create(Guid postId, Guid authorId, string authorName, ReplyText text, DateTime now) => new()
    {
        Id = Guid.CreateVersion7(new DateTimeOffset(now, TimeSpan.Zero)), PostId = postId, AuthorId = authorId,
        AuthorName = authorName, Content = text.Content, CreatedAt = now, UpdatedAt = now,
    };

    /// <summary>The question the report saga asks about a reported reply (02 §5).</summary>
    public bool IsWrittenBy(Guid userId) => AuthorId == userId;
}
