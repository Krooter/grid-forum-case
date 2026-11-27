using Forum.Common.Domain;
using Posts.Domain;

namespace Posts.Application;

/// <summary>The use cases behind the HTTP API of spec/features/02-posts.md §3 and §4.</summary>
public sealed class PostService(
    IPostRepository posts,
    IBlockedAuthorRepository blockedAuthors,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int ListLimit = 100;

    /// <summary>
    /// The database keeps a time to the microsecond, the clock is finer. The time is cut here, so
    /// the post in the answer to a write is exactly the post a later read returns.
    /// </summary>
    private DateTime Now
    {
        get
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        }
    }

    public async Task<IReadOnlyList<PostDto>> ListAsync(Guid? authorId, CancellationToken cancellationToken) =>
        (await posts.ListOfUnblockedAuthorsAsync(authorId, ListLimit, cancellationToken))
        .Select(PostDto.From)
        .ToList();

    /// <summary>One post, also when its author is blocked, so support can read a reported post (02 §4).</summary>
    public async Task<PostDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await posts.FindViewAsync(id, cancellationToken) is { } view ? PostDto.From(view) : null;

    /// <summary>The author is the caller, as the token names them; a request never names its author (02 §1).</summary>
    public async Task<WritePostResult> CreateAsync(Guid authorId, string authorName, string? title, string? content, CancellationToken cancellationToken)
    {
        if (PostText.TryCreate(title, content) is not { } text) return new WritePostResult.Invalid();
        if (await blockedAuthors.IsBlockedAsync(authorId, cancellationToken)) return new WritePostResult.AccountBlocked();

        var post = Post.Create(authorId, authorName, text, Now);
        posts.Add(post);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new WritePostResult.Saved(PostDto.From(new PostView(post, AuthorBlocked: false, ReplyCount: 0)));
    }

    /// <summary>Replaces the title and the content. The author only: support can delete a post, not rewrite it (02 §3).</summary>
    public async Task<WritePostResult> EditAsync(Guid id, Guid callerId, string? title, string? content, CancellationToken cancellationToken)
    {
        if (PostText.TryCreate(title, content) is not { } text) return new WritePostResult.Invalid();
        if (await blockedAuthors.IsBlockedAsync(callerId, cancellationToken)) return new WritePostResult.AccountBlocked();

        // The update and the read of what it wrote are one transaction: the update holds the row
        // until the commit, so the post that is returned is the post as this edit left it.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        if (!await posts.UpdateAsync(id, authorId: callerId, text, Now, cancellationToken))
            return await posts.ExistsAsync(id, cancellationToken) ? new WritePostResult.NotAllowed() : new WritePostResult.NotFound();

        var view = (await posts.FindViewAsync(id, cancellationToken))!; // it can't be deleted while the update holds its row
        await transaction.CommitAsync(cancellationToken);
        return new WritePostResult.Saved(PostDto.From(view));
    }

    /// <summary>Deletes the post, and by the foreign key its replies, for its author or for support (02 §3).</summary>
    public async Task<DeletePostResult> DeleteAsync(Guid id, Guid callerId, bool callerIsSupport, CancellationToken cancellationToken)
    {
        if (await blockedAuthors.IsBlockedAsync(callerId, cancellationToken)) return DeletePostResult.AccountBlocked;

        if (await posts.DeleteAsync(id, onlyIfAuthorId: callerIsSupport ? null : callerId, cancellationToken)) return DeletePostResult.Deleted;

        // The delete removed nothing: because there is no such post, or because it is someone else's?
        return await posts.ExistsAsync(id, cancellationToken) ? DeletePostResult.NotAllowed : DeletePostResult.NotFound;
    }
}
