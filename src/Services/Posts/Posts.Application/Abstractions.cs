using Posts.Domain;

namespace Posts.Application;

/// <summary>What the use cases need from storage for posts. Implemented on EF Core in Posts.Infrastructure.</summary>
public interface IPostRepository
{
    /// <summary>The post as it is now. Reads only; no lock.</summary>
    Task<Post?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The post, whether its author is blocked, and its replies by authors who aren't, from one query.</summary>
    Task<PostView?> FindViewAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The posts with the latest activity, latest first, without the posts of blocked authors, each
    /// with its count of replies by authors who aren't blocked (02 §1, §4). Blocked authors' posts are
    /// left out by the query, before the limit, so the list is still the <paramref name="limit"/> that can be shown.
    /// </summary>
    Task<IReadOnlyList<PostView>> ListOfUnblockedAuthorsAsync(Guid? authorId, int limit, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    void Add(Post post);

    /// <summary>
    /// Replaces the title and the content of the post if <paramref name="authorId"/> wrote it, in one
    /// statement: the author is part of the update's condition, not a check before it (C-05).
    /// </summary>
    /// <returns><c>false</c> when nothing was changed: no such post, or not by that author.</returns>
    Task<bool> UpdateAsync(Guid id, Guid authorId, PostText text, DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the post, in one statement. With <paramref name="onlyIfAuthorId"/>, only if that account
    /// wrote it: the author is part of the delete's condition, not a check before it (C-05).
    /// </summary>
    /// <returns><c>false</c> when nothing was deleted: no such post, or not by that author.</returns>
    Task<bool> DeleteAsync(Guid id, Guid? onlyIfAuthorId, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the post's last reply time to <paramref name="time"/> unless it is already as late, in one
    /// statement whose condition holds the comparison (02 §2, C-05): of two replies at the same
    /// moment, the later time stays, whichever commits last.
    /// </summary>
    Task MoveLastReplyForwardAsync(Guid postId, DateTime time, CancellationToken cancellationToken);
}

/// <summary>A post as the API reads it: the row, and what is counted around it at the time of the read.</summary>
public sealed record PostView(Post Post, bool AuthorBlocked, int ReplyCount);

/// <summary>What the use cases need from storage for replies (02 §2). Implemented on EF Core in Posts.Infrastructure.</summary>
public interface IReplyRepository
{
    /// <summary>The reply as it is now. Reads only; no lock.</summary>
    Task<Reply?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The reply, and whether its author is blocked at the time of the read, from one query.</summary>
    Task<(Reply Reply, bool AuthorBlocked)?> FindWithAuthorBlockedAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The post's replies, oldest first, without the replies of blocked authors (02 §4).</summary>
    Task<IReadOnlyList<Reply>> ListOfUnblockedAuthorsAsync(Guid postId, int limit, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Added and saved by the caller; the foreign key to the post refuses a reply to a post that is gone.</summary>
    void Add(Reply reply);

    /// <summary>Replaces the content if <paramref name="authorId"/> wrote the reply, in one statement (C-05).</summary>
    /// <returns><c>false</c> when nothing was changed: no such reply, or not by that author.</returns>
    Task<bool> UpdateAsync(Guid id, Guid authorId, ReplyText text, DateTime now, CancellationToken cancellationToken);

    /// <summary>Deletes the reply, in one statement; with <paramref name="onlyIfAuthorId"/>, only if that account wrote it (C-05).</summary>
    /// <returns><c>false</c> when nothing was deleted: no such reply, or not by that author.</returns>
    Task<bool> DeleteAsync(Guid id, Guid? onlyIfAuthorId, CancellationToken cancellationToken);
}

/// <summary>posts-service's own list of blocked accounts (spec/features/02-posts.md §4).</summary>
public interface IBlockedAuthorRepository
{
    Task<bool> IsBlockedAsync(Guid userId, CancellationToken cancellationToken);

    void Add(BlockedAuthor blockedAuthor);

    /// <summary>Takes the account out of the blocked authors. For an account that isn't there, nothing happens.</summary>
    Task RemoveAsync(Guid userId, CancellationToken cancellationToken);
}
