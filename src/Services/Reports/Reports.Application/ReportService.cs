using Forum.Common.Domain;
using Forum.Contracts;
using Forum.EventBus;
using Reports.Domain;

namespace Reports.Application;

/// <summary>The use cases behind the HTTP API of spec/features/03-reporting.md and 04-blocking.md.</summary>
public sealed class ReportService(
    IReportRepository reports,
    IReportedUserRepository reportedUsers,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    ReportsOptions options,
    TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Saga step 1. The report, its saga and the first command are saved together: a stored report
    /// always has its ValidatePost on the way, and a refused one leaves nothing behind.
    /// </summary>
    public async Task<FileReportResult> FileAsync(Guid reporterId, Guid reportedUserId, Guid postId, string? reason, CancellationToken cancellationToken)
    {
        reason = reason?.Trim() ?? "";
        if (reportedUserId == Guid.Empty || postId == Guid.Empty || !Report.IsValidReason(reason)) return new FileReportResult.Invalid();
        if (reportedUserId == reporterId) return new FileReportResult.CannotReportSelf();
        if (await reportedUsers.IsBlockedAsync(reporterId, cancellationToken)) return new FileReportResult.ReporterBlocked();
        if (await reportedUsers.IsBlockedAsync(reportedUserId, cancellationToken)) return new FileReportResult.UserAlreadyBlocked();

        var report = Report.File(reporterId, reportedUserId, postId, reason, Now);
        reports.Add(report, ReportSaga.Start(report.Id, Now));
        eventBus.Publish(new ValidatePost(report.Id, report.PostId, report.ReportedUserId), correlationId: report.Id);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            return await reports.FindLiveReportIdAsync(reporterId, reportedUserId, cancellationToken) is { } existing
                ? new FileReportResult.Duplicate(existing)
                : new FileReportResult.PostAlreadyReported();
        }

        return new FileReportResult.Filed(ReportDto.From(report));
    }

    public async Task<WithdrawResult> WithdrawAsync(Guid reportId, Guid callerId, CancellationToken cancellationToken)
    {
        if (await reportedUsers.IsBlockedAsync(callerId, cancellationToken)) return WithdrawResult.CallerBlocked;

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        if (await reports.LockAsync(reportId, Now, cancellationToken) is not var (report, saga) || report.ReporterId != callerId)
            return WithdrawResult.NotFound;
        if (!report.IsLive) return WithdrawResult.Closed;

        var reportedUser = await reportedUsers.LockAsync(report.ReportedUserId, Now, cancellationToken);
        if (reportedUser.BlockInProgress) return WithdrawResult.BlockInProgress;

        report.Withdraw(Now);
        saga.Cancel(Now);
        await unitOfWork.SaveChangesAsync(cancellationToken); // so the count below sees the withdrawal

        reportedUser.Recount(await reports.CountAcceptedAsync(reportedUser.UserId, cancellationToken), Now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return WithdrawResult.Withdrawn;
    }

    /// <summary>The report with its saga, for its reporter or for support; <c>null</c> for anyone else.</summary>
    public async Task<ReportDetailsDto?> GetAsync(Guid id, Guid callerId, bool callerIsSupport, CancellationToken cancellationToken)
    {
        var report = await reports.FindAsync(id, cancellationToken);
        if (report is null || (report.ReporterId != callerId && !callerIsSupport)) return null;

        var saga = await reports.FindSagaAsync(id, cancellationToken);
        return new ReportDetailsDto(
            report.Id, report.ReporterId, report.ReportedUserId, report.PostId, report.Reason,
            report.Status, report.RejectionReason, report.CreatedAt, report.UpdatedAt,
            saga is null ? null : new SagaDto(saga.State, saga.History.Select(step => new SagaStepDto(step.At, step.From, step.To, step.Trigger)).ToList()));
    }

    public async Task<IReadOnlyList<ReportDto>> ListAsync(Guid? reporterId, Guid? reportedUserId, ReportStatus? status, CancellationToken cancellationToken) =>
        (await reports.ListAsync(reporterId, reportedUserId, status, cancellationToken)).Select(ReportDto.From).ToList();

    public async Task<IReadOnlyList<ReportedUserDto>> ReportedUsersAsync(CancellationToken cancellationToken) =>
        (await reportedUsers.ListAsync(cancellationToken)).Select(View).ToList();

    public async Task<ReportedUserDto?> ReportedUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await reportedUsers.FindAsync(userId, cancellationToken) is { } reportedUser ? View(reportedUser) : null;

    private ReportedUserDto View(ReportedUser user) => new(
        user.UserId, user.AcceptedReports, options.BlockThreshold, user.BlockRequestedAt, user.BlockedAt, user.BlockFailure);
}
