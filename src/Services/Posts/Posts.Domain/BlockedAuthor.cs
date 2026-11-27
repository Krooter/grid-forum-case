using Forum.Common.Domain;

namespace Posts.Domain;

/// <summary>
/// posts-service's own copy of "this account is blocked" (spec/features/02-posts.md §4): one row
/// per blocked account, there from UserBlocked until UserUnblocked. The id is the account's, so a
/// repeated UserBlocked, or two at the same moment, can only ever be one row (C-04, C-05).
/// </summary>
public sealed class BlockedAuthor : Entity<Guid>
{
    private BlockedAuthor() { } // EF Core

    public Guid UserId => Id;

    /// <summary>When posts-service learned of the block.</summary>
    public DateTime BlockedAt { get; private set; }

    public static BlockedAuthor Since(Guid userId, DateTime now) => new() { Id = userId, BlockedAt = now };
}
