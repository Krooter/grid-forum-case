using Forum.Common.Domain;
using Forum.Contracts;
using Forum.EventBus;
using Moderation.Domain;

namespace Moderation.Application;

/// <summary>
/// Step 3 of the report saga (spec/references/10-report-saga.md §2): assess the post, store the
/// assessment and reply with <see cref="ReportAssessed"/>. It runs in the transaction that holds
/// the message's inbox row, so the inbox row, the assessment and the reply commit together.
/// </summary>
public sealed class AssessReportHandler(
    IAssessor assessor,
    IRuleRepository rules,
    IAssessmentRepository assessments,
    IUnitOfWork unitOfWork,
    IEventBus eventBus,
    TimeProvider clock) : IMessageHandler<AssessReport>
{
    public async Task HandleAsync(AssessReport message, MessageContext context, CancellationToken cancellationToken)
    {
        if (await assessments.ExistsAsync(message.ReportId, cancellationToken)) return;

        var activeRules = await rules.ActiveAsync(cancellationToken);
        var verdict = await assessor.AssessAsync(
            activeRules, new ReportedPost(message.PostTitle, message.PostContent, message.ReportReason), cancellationToken);

        assessments.Add(Assessment.Record(message.ReportId, message.PostId, verdict, clock.GetUtcNow().UtcDateTime));
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            return;
        }

        eventBus.Publish(
            new ReportAssessed(message.ReportId, verdict.IsViolation, verdict.RuleCode, verdict.Rationale, verdict.Assessor),
            correlationId: message.ReportId);
    }
}
