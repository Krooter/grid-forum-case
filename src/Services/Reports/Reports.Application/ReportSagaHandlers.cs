using Forum.Common.Domain;
using Forum.Contracts;
using Forum.EventBus;
using Reports.Domain;

namespace Reports.Application;

/// <summary>
/// The orchestrator's side of the saga (spec/references/10-report-saga.md): one handler per reply.
/// Each runs in the transaction that holds the message's inbox row, so the state change and the
/// next command commit with it. Whether a reply is acted on is the saga's decision
/// (<see cref="ReportSaga"/>); the handler applies it and sends the next command.
/// </summary>
public sealed class ReportSagaHandlers(
    IReportRepository reports,
    IReportedUserRepository reportedUsers,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    ReportsOptions options,
    TimeProvider clock) :
    IMessageHandler<PostValidated>,
    IMessageHandler<PostValidationFailed>,
    IMessageHandler<ReportAssessed>,
    IMessageHandler<UserBlocked>,
    IMessageHandler<UserBlockFailed>,
    IMessageHandler<UserUnblocked>
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>The post is by the reported user: ask moderation-service whether it breaks a rule.</summary>
    public async Task HandleAsync(PostValidated message, MessageContext context, CancellationToken cancellationToken)
    {
        if (await reports.LockAsync(message.ReportId, Now, cancellationToken) is not var (report, saga)) return;
        if (!saga.PostValidated(Now)) return;

        eventBus.Publish(new AssessReport(report.Id, message.PostId, message.Title, message.Content, report.Reason), correlationId: report.Id);
    }

    /// <summary>The report doesn't point at a post by the reported user. Compensation: reject it, which frees the reporter's slot.</summary>
    public async Task HandleAsync(PostValidationFailed message, MessageContext context, CancellationToken cancellationToken)
    {
        if (await reports.LockAsync(message.ReportId, Now, cancellationToken) is not var (report, saga)) return;
        if (!saga.PostValidationFailed(Now)) return;

        report.Reject(message.Reason, Now);
    }

    public async Task HandleAsync(ReportAssessed message, MessageContext context, CancellationToken cancellationToken)
    {
        if (await reports.LockAsync(message.ReportId, Now, cancellationToken) is not var (report, saga)) return;
        if (!saga.IsWaitingForVerdict) return;

        if (!message.IsViolation)
        {
            report.Reject(Report.NoViolation, Now);
            saga.Assessed(isViolation: false, blockRequested: false, Now);
            return;
        }

        // Accept, count and decide on the block with the reported user's row locked: the fifth
        // and the sixth report can't both see "four so far" (D-08).
        report.Accept(Now);
        await unitOfWork.SaveChangesAsync(cancellationToken); // so the count below sees this report

        var reportedUser = await reportedUsers.LockAsync(report.ReportedUserId, Now, cancellationToken);
        reportedUser.Recount(await reports.CountAcceptedAsync(reportedUser.UserId, cancellationToken), Now);

        var blockDue = reportedUser.IsBlockDue(options.BlockThreshold);
        if (blockDue)
        {
            reportedUser.RequestBlock(Now);
            eventBus.Publish(new BlockUser(reportedUser.UserId, report.Id, reportedUser.BlockReason), correlationId: report.Id);
        }

        saga.Assessed(isViolation: true, blockRequested: blockDue, Now);
    }

    public async Task HandleAsync(UserBlocked message, MessageContext context, CancellationToken cancellationToken)
    {
        var reportedUser = await reportedUsers.LockAsync(message.UserId, Now, cancellationToken);
        reportedUser.Blocked(Now);

        foreach (var saga in await reports.LockSagasWaitingForBlockAsync(message.UserId, Now, cancellationToken))
            saga.UserBlocked(Now);
    }

    /// <summary>Compensation for step 4: the block wasn't applied, so the request is taken back and can be made again.</summary>
    public async Task HandleAsync(UserBlockFailed message, MessageContext context, CancellationToken cancellationToken)
    {
        var reportedUser = await reportedUsers.LockAsync(message.UserId, Now, cancellationToken);
        reportedUser.BlockFailed(message.Reason, Now);

        foreach (var saga in await reports.LockSagasWaitingForBlockAsync(message.UserId, Now, cancellationToken))
            saga.UserBlockFailed(Now);
    }

    /// <summary>Support lifted the block: the reports that led to it are resolved and the count starts again (D-10).</summary>
    public async Task HandleAsync(UserUnblocked message, MessageContext context, CancellationToken cancellationToken)
    {
        var reportedUser = await reportedUsers.LockAsync(message.UserId, Now, cancellationToken);

        foreach (var report in await reports.AcceptedOnAsync(message.UserId, cancellationToken))
            report.Resolve(Now);
        reportedUser.Unblocked(Now);
    }
}
