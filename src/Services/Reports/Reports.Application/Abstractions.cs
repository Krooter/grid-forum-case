using Reports.Domain;

namespace Reports.Application;

/// <summary>What the use cases need from storage for reports and their sagas. Implemented on EF Core in Reports.Infrastructure.</summary>
public interface IReportRepository
{
    Task<Report?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The saga of a report with its history, oldest step first.</summary>
    Task<ReportSaga?> FindSagaAsync(Guid reportId, CancellationToken cancellationToken);

    /// <summary>The newest reports first, narrowed by whichever arguments are given.</summary>
    Task<IReadOnlyList<Report>> ListAsync(Guid? reporterId, Guid? reportedUserId, ReportStatus? status, CancellationToken cancellationToken);

    /// <summary>The id of the reporter's live report on that user, when there is one.</summary>
    Task<Guid?> FindLiveReportIdAsync(Guid reporterId, Guid reportedUserId, CancellationToken cancellationToken);

    void Add(Report report, ReportSaga saga);

    /// <summary>
    /// Locks the saga row of a report for the rest of the transaction and loads both, so two replies
    /// about one report are handled one after the other. <c>null</c> when there is no such report.
    /// </summary>
    Task<(Report Report, ReportSaga Saga)?> LockAsync(Guid reportId, DateTime now, CancellationToken cancellationToken);

    /// <summary>Locks and loads the sagas that wait for the block of that user.</summary>
    Task<IReadOnlyList<ReportSaga>> LockSagasWaitingForBlockAsync(Guid reportedUserId, DateTime now, CancellationToken cancellationToken);

    Task<int> CountAcceptedAsync(Guid reportedUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Report>> AcceptedOnAsync(Guid reportedUserId, CancellationToken cancellationToken);
}

public interface IReportedUserRepository
{
    Task<ReportedUser?> FindAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportedUser>> ListAsync(CancellationToken cancellationToken);

    /// <summary>reports-service's own copy of "is this account blocked", kept current by UserBlocked and UserUnblocked.</summary>
    Task<bool> IsBlockedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the reported user's row for the rest of the transaction, creating it first if this is
    /// their first report. Everything that changes the count holds this lock, always taken after the
    /// saga row (D-08, D-22).
    /// </summary>
    Task<ReportedUser> LockAsync(Guid userId, DateTime now, CancellationToken cancellationToken);
}

public sealed class ReportsOptions
{
    /// <summary>Accepted reports, from different reporters, that block the reported user.</summary>
    public int BlockThreshold { get; set; } = 5;
}
