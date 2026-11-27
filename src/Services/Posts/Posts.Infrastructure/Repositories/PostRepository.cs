using Microsoft.EntityFrameworkCore;
using Posts.Application;
using Posts.Domain;

namespace Posts.Infrastructure.Repositories;

public sealed class PostRepository(PostsDbContext db) : IPostRepository
{
    public Task<Post?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Posts.AsNoTracking().SingleOrDefaultAsync(post => post.Id == id, cancellationToken);

    public Task<PostView?> FindViewAsync(Guid id, CancellationToken cancellationToken) =>
        Views(db.Posts.AsNoTracking().Where(post => post.Id == id)).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PostView>> ListOfUnblockedAuthorsAsync(Guid? authorId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Posts.AsNoTracking().Where(post => !db.BlockedAuthors.Any(blocked => blocked.Id == post.AuthorId));
        if (authorId is not null) query = query.Where(post => post.AuthorId == authorId);
        // Latest activity first (02 §1): the last reply, or the creation while there is none.
        query = query.OrderByDescending(post => post.LastReplyAt ?? post.CreatedAt).ThenByDescending(post => post.Id).Take(limit);
        return await Views(query).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Each post with whether its author is blocked and its count of replies by authors who aren't
    /// (02 §3, §4), as subqueries of the one statement.
    /// </summary>
    private IQueryable<PostView> Views(IQueryable<Post> posts) =>
        posts.Select(post => new PostView(
            post,
            db.BlockedAuthors.Any(blocked => blocked.Id == post.AuthorId),
            db.Replies.Count(reply => reply.PostId == post.Id && !db.BlockedAuthors.Any(blocked => blocked.Id == reply.AuthorId))));

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        db.Posts.AnyAsync(post => post.Id == id, cancellationToken);

    public void Add(Post post) => db.Posts.Add(post);

    public async Task<bool> UpdateAsync(Guid id, Guid authorId, PostText text, DateTime now, CancellationToken cancellationToken) =>
        await db.Posts
            .Where(post => post.Id == id && post.AuthorId == authorId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(post => post.Title, text.Title)
                    .SetProperty(post => post.Content, text.Content)
                    .SetProperty(post => post.UpdatedAt, now),
                cancellationToken) == 1;

    public async Task<bool> DeleteAsync(Guid id, Guid? onlyIfAuthorId, CancellationToken cancellationToken)
    {
        var query = db.Posts.Where(post => post.Id == id);
        if (onlyIfAuthorId is not null) query = query.Where(post => post.AuthorId == onlyIfAuthorId);
        return await query.ExecuteDeleteAsync(cancellationToken) == 1;
    }

    public Task MoveLastReplyForwardAsync(Guid postId, DateTime time, CancellationToken cancellationToken) =>
        db.Posts
            .Where(post => post.Id == postId && (post.LastReplyAt == null || post.LastReplyAt < time))
            .ExecuteUpdateAsync(setters => setters.SetProperty(post => post.LastReplyAt, time), cancellationToken);
}

public sealed class ReplyRepository(PostsDbContext db) : IReplyRepository
{
    public Task<Reply?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Replies.AsNoTracking().SingleOrDefaultAsync(reply => reply.Id == id, cancellationToken);

    public async Task<(Reply Reply, bool AuthorBlocked)?> FindWithAuthorBlockedAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Replies.AsNoTracking()
            .Where(reply => reply.Id == id)
            .Select(reply => new { Reply = reply, AuthorBlocked = db.BlockedAuthors.Any(blocked => blocked.Id == reply.AuthorId) })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.Reply, found.AuthorBlocked);
    }

    public async Task<IReadOnlyList<Reply>> ListOfUnblockedAuthorsAsync(Guid postId, int limit, CancellationToken cancellationToken) =>
        await db.Replies.AsNoTracking()
            .Where(reply => reply.PostId == postId && !db.BlockedAuthors.Any(blocked => blocked.Id == reply.AuthorId))
            .OrderBy(reply => reply.CreatedAt).ThenBy(reply => reply.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        db.Replies.AnyAsync(reply => reply.Id == id, cancellationToken);

    public void Add(Reply reply) => db.Replies.Add(reply);

    public async Task<bool> UpdateAsync(Guid id, Guid authorId, ReplyText text, DateTime now, CancellationToken cancellationToken) =>
        await db.Replies
            .Where(reply => reply.Id == id && reply.AuthorId == authorId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(reply => reply.Content, text.Content).SetProperty(reply => reply.UpdatedAt, now),
                cancellationToken) == 1;

    public async Task<bool> DeleteAsync(Guid id, Guid? onlyIfAuthorId, CancellationToken cancellationToken)
    {
        var query = db.Replies.Where(reply => reply.Id == id);
        if (onlyIfAuthorId is not null) query = query.Where(reply => reply.AuthorId == onlyIfAuthorId);
        return await query.ExecuteDeleteAsync(cancellationToken) == 1;
    }
}

public sealed class BlockedAuthorRepository(PostsDbContext db) : IBlockedAuthorRepository
{
    public Task<bool> IsBlockedAsync(Guid userId, CancellationToken cancellationToken) =>
        db.BlockedAuthors.AnyAsync(blocked => blocked.Id == userId, cancellationToken);

    /// <summary>
    /// The row is added and saved by the caller, and the primary key refuses a second one. Inside
    /// a transaction EF Core saves behind a savepoint and rolls back to it when a save fails, so a
    /// refused row leaves the transaction of the message's inbox row usable.
    /// </summary>
    public void Add(BlockedAuthor blockedAuthor) => db.BlockedAuthors.Add(blockedAuthor);

    public Task RemoveAsync(Guid userId, CancellationToken cancellationToken) =>
        db.BlockedAuthors.Where(blocked => blocked.Id == userId).ExecuteDeleteAsync(cancellationToken);
}
