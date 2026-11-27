using Posts.Domain;

namespace Posts.Application;

/// <summary>A post as a response shows it (spec/features/02-posts.md §3), in the field order of the spec.</summary>
/// <param name="AuthorBlocked">Not stored with the post: whether the author is among the blocked authors at the time of the read.</param>
/// <param name="ReplyCount">The replies by authors who aren't blocked, at the time of the read (02 §3).</param>
public sealed record PostDto(
    Guid Id, Guid AuthorId, string AuthorName, string Title, string Content,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime LastActivityAt, int ReplyCount, bool AuthorBlocked)
{
    public static PostDto From(PostView view) => new(
        view.Post.Id, view.Post.AuthorId, view.Post.AuthorName, view.Post.Title, view.Post.Content,
        view.Post.CreatedAt, view.Post.UpdatedAt, view.Post.LastActivityAt, view.ReplyCount, view.AuthorBlocked);
}

/// <summary>A reply as a response shows it (spec/features/02-posts.md §3), in the field order of the spec.</summary>
public sealed record ReplyDto(
    Guid Id, Guid PostId, Guid AuthorId, string AuthorName, string Content,
    DateTime CreatedAt, DateTime UpdatedAt, bool AuthorBlocked)
{
    public static ReplyDto From(Reply reply, bool authorBlocked) => new(
        reply.Id, reply.PostId, reply.AuthorId, reply.AuthorName, reply.Content, reply.CreatedAt, reply.UpdatedAt, authorBlocked);
}

/// <summary>The outcome of creating or editing a post, in the order the checks run (02 §3).</summary>
public abstract record WritePostResult
{
    public sealed record Saved(PostDto Post) : WritePostResult;
    public sealed record Invalid : WritePostResult;
    public sealed record AccountBlocked : WritePostResult;
    public sealed record NotFound : WritePostResult;
    public sealed record NotAllowed : WritePostResult;
}

public enum DeletePostResult { Deleted, AccountBlocked, NotFound, NotAllowed }

/// <summary>The outcome of writing a reply, in the order the checks run (02 §3). <c>NotFound</c> is the post on a create, the reply otherwise.</summary>
public abstract record WriteReplyResult
{
    public sealed record Saved(ReplyDto Reply) : WriteReplyResult;
    public sealed record Invalid : WriteReplyResult;
    public sealed record AccountBlocked : WriteReplyResult;
    public sealed record NotFound : WriteReplyResult;
    public sealed record NotAllowed : WriteReplyResult;
}

public enum DeleteReplyResult { Deleted, AccountBlocked, NotFound, NotAllowed }
