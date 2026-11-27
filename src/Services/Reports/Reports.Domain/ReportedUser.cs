using Forum.Common.Domain;

namespace Reports.Domain;

/// <summary>
/// One row per reported user: the count of accepted reports, and the guard that asks for the block
/// once (spec/features/04-blocking.md, D-08). The row is locked whenever the count changes.
/// </summary>
public sealed class ReportedUser : Entity<Guid>, IAggregateRoot
{
    private ReportedUser() { } // EF Core

    public Guid UserId => Id;
    public int AcceptedReports { get; private set; }
    public DateTime? BlockRequestedAt { get; private set; }
    public DateTime? BlockedAt { get; private set; }
    public string? BlockFailure { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static ReportedUser For(Guid userId, DateTime now) => new() { Id = userId, UpdatedAt = now };

    public bool IsBlocked => BlockedAt is not null;

    /// <summary>From the moment the block is requested, the reports that led to it can't be withdrawn.</summary>
    public bool BlockInProgress => BlockRequestedAt is not null;

    /// <summary>
    /// Stores the number of accepted reports, counted from the reports table. Counting again, instead
    /// of adding one, gives the same answer however often it runs.
    /// </summary>
    public void Recount(int acceptedReports, DateTime now)
    {
        AcceptedReports = acceptedReports;
        UpdatedAt = now;
    }

    /// <summary>
    /// Requirement 3: the block is due when the accepted reports reach the threshold, and it is asked
    /// for once. The count is the number of different reporters, because a reporter holds at most one
    /// live report per reported user.
    /// </summary>
    public bool IsBlockDue(int threshold) => AcceptedReports >= threshold && !BlockInProgress;

    public void RequestBlock(DateTime now)
    {
        BlockRequestedAt = now;
        BlockFailure = null;
        UpdatedAt = now;
    }

    public string BlockReason => $"{AcceptedReports} accepted reports";

    /// <summary>users-service confirmed the block.</summary>
    public void Blocked(DateTime now)
    {
        BlockedAt ??= now;
        BlockRequestedAt ??= now;
        UpdatedAt = now;
    }

    /// <summary>Compensation: the block wasn't applied, so the request is taken back and can be made again.</summary>
    public void BlockFailed(string reason, DateTime now)
    {
        BlockRequestedAt = null;
        BlockFailure = reason;
        UpdatedAt = now;
    }

    /// <summary>Support lifted the block: the count starts again (D-10).</summary>
    public void Unblocked(DateTime now)
    {
        AcceptedReports = 0;
        BlockRequestedAt = null;
        BlockedAt = null;
        BlockFailure = null;
        UpdatedAt = now;
    }
}
