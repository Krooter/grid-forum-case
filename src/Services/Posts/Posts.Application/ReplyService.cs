using Forum.Common.Domain;
using Posts.Domain;

namespace Posts.Application;

/// <summary>The use cases behind the reply routes of spec/features/02-posts.md §2 to §4 (D-24).</summary>
public sealed class ReplyService(
    IReplyRepository replies,
    IPostRepository posts,
    IBlockedAuthorRepository blockedAuthors,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int ListLimit = 500;

    /// <summary>Cut to the microsecond the database keeps, as in <see cref="PostService"/>.</summary>
    private DateTime Now
    {
        get
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        }
    }

    /// <returns><c>null</c> when there is no such post.</returns>
    public async Task<IReadOnlyList<ReplyDto>?> ListAsync(Guid postId, CancellationToken cancellationToken)
    {
        if (!await posts.ExistsAsync(postId, cancellationToken)) return null;
        return (await replies.ListOfUnblockedAuthorsAsync(postId, ListLimit, cancellationToken))
            .Select(reply => ReplyDto.From(reply, authorBlocked: false))
            .ToList();
    }

    /// <summary>One reply, also when its author is blocked, so support can read a reported reply (02 §4).</summary>
    public async Task<ReplyDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await replies.FindWithAuthorBlockedAsync(id, cancellationToken) is var (reply, authorBlocked)
            ? ReplyDto.From(reply, authorBlocked)
            : null;

    /// <summary>
    /// Adds a reply and moves the post's last reply time forward, in one transaction (02 §2). The
    /// post isn't read first: the foreign key refuses a reply to a post that doesn't exist or is
    /// deleted at the same moment (C-05).
    /// </summary>
    public async Task<WriteReplyResult> CreateAsync(Guid postId, Guid authorId, string authorName, string? content, CancellationToken cancellationToken)
    {
        if (ReplyText.TryCreate(content) is not { } text) return new WriteReplyResult.Invalid();
        if (await blockedAuthors.IsBlockedAsync(authorId, cancellationToken)) return new WriteReplyResult.AccountBlocked();

        var reply = Reply.Create(postId, authorId, authorName, text, Now);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        replies.Add(reply);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ForeignKeyException)
        {
            return new WriteReplyResult.NotFound();
        }

        await posts.MoveLastReplyForwardAsync(postId, reply.CreatedAt, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new WriteReplyResult.Saved(ReplyDto.From(reply, authorBlocked: false));
    }

    /// <summary>Replaces the content. The author only: support can delete a reply, not rewrite it (02 §3).</summary>
    public async Task<WriteReplyResult> EditAsync(Guid id, Guid callerId, string? content, CancellationToken cancellationToken)
    {
        if (ReplyText.TryCreate(content) is not { } text) return new WriteReplyResult.Invalid();
        if (await blockedAuthors.IsBlockedAsync(callerId, cancellationToken)) return new WriteReplyResult.AccountBlocked();

        // As for a post: the update holds the row until the commit, so the read returns this edit.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        if (!await replies.UpdateAsync(id, authorId: callerId, text, Now, cancellationToken))
            return await replies.ExistsAsync(id, cancellationToken) ? new WriteReplyResult.NotAllowed() : new WriteReplyResult.NotFound();

        var reply = (await replies.FindAsync(id, cancellationToken))!;
        await transaction.CommitAsync(cancellationToken);
        return new WriteReplyResult.Saved(ReplyDto.From(reply, authorBlocked: false));
    }

    /// <summary>Deletes the reply, for its author or for support (02 §3). The post's last reply time stays (02 §1).</summary>
    public async Task<DeleteReplyResult> DeleteAsync(Guid id, Guid callerId, bool callerIsSupport, CancellationToken cancellationToken)
    {
        if (await blockedAuthors.IsBlockedAsync(callerId, cancellationToken)) return DeleteReplyResult.AccountBlocked;

        if (await replies.DeleteAsync(id, onlyIfAuthorId: callerIsSupport ? null : callerId, cancellationToken)) return DeleteReplyResult.Deleted;

        return await replies.ExistsAsync(id, cancellationToken) ? DeleteReplyResult.NotAllowed : DeleteReplyResult.NotFound;
    }
}
