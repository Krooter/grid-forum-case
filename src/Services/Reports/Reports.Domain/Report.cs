using Forum.Common.Domain;

namespace Reports.Domain;

public enum ReportStatus { Pending, Accepted, Rejected, Withdrawn, Resolved }

/// <summary>
/// One user's report on another, about one post (spec/features/03-reporting.md §1). The entity
/// keeps its own rules: what a valid report is, and which status can follow which.
/// </summary>
public sealed class Report : Entity<Guid>, IAggregateRoot
{
    public const int MaxReasonLength = 1000;
    public const string NoViolation = "no-violation";

    private Report() { } // EF Core

    public Guid ReporterId { get; private set; }
    public Guid ReportedUserId { get; private set; }
    public Guid PostId { get; private set; }
    public string Reason { get; private set; } = "";
    public ReportStatus Status { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>A reason is 1 to 1000 characters that the database can store.</summary>
    public static bool IsValidReason(string reason) => reason.Length is >= 1 and <= MaxReasonLength && !reason.Contains('\0');

    public static Report File(Guid reporterId, Guid reportedUserId, Guid postId, string reason, DateTime now)
    {
        if (reporterId == reportedUserId) throw new ArgumentException("A user can't report themself.", nameof(reportedUserId));
        if (!IsValidReason(reason)) throw new ArgumentException("A report needs a reason of 1 to 1000 characters.", nameof(reason));

        return new Report
        {
            Id = Guid.CreateVersion7(new DateTimeOffset(now, TimeSpan.Zero)), ReporterId = reporterId, ReportedUserId = reportedUserId, PostId = postId,
            Reason = reason, Status = ReportStatus.Pending, CreatedAt = now, UpdatedAt = now,
        };
    }

    /// <summary>A live report holds the reporter's one slot for the reported user (D-06, D-07).</summary>
    public bool IsLive => Status is ReportStatus.Pending or ReportStatus.Accepted;

    /// <summary>The post is by the reported user and breaks a rule: the report counts.</summary>
    public void Accept(DateTime now) => Change(ReportStatus.Accepted, null, now);

    /// <summary>The saga's compensation for step 1: the report doesn't count, and the reporter's slot is free again.</summary>
    public void Reject(string reason, DateTime now) => Change(ReportStatus.Rejected, reason, now);

    public void Withdraw(DateTime now)
    {
        if (!IsLive) throw new InvalidOperationException("Only a pending or accepted report can be withdrawn.");
        Change(ReportStatus.Withdrawn, null, now);
    }

    /// <summary>Support lifted the block this report led to (D-10).</summary>
    public void Resolve(DateTime now) => Change(ReportStatus.Resolved, null, now);

    private void Change(ReportStatus status, string? rejectionReason, DateTime now)
    {
        Status = status;
        RejectionReason = rejectionReason;
        UpdatedAt = now;
    }
}
