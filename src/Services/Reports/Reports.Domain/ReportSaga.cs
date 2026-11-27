using Forum.Common.Domain;

namespace Reports.Domain;

public enum SagaState { ValidatingPost, AssessingContent, BlockingUser, Completed, Rejected, Failed, Cancelled }

/// <summary>One transition of a saga, kept so the path a report took can be read back.</summary>
public sealed class SagaStep
{
    private SagaStep() { } // EF Core

    internal SagaStep(Guid reportId, SagaState from, SagaState to, string trigger, DateTime at) =>
        (ReportId, From, To, Trigger, At) = (reportId, from, to, trigger, at);

    public long Id { get; private set; }
    public Guid ReportId { get; private set; }
    public DateTime At { get; private set; }
    public SagaState From { get; private set; }
    public SagaState To { get; private set; }
    public string Trigger { get; private set; } = "";
}

/// <summary>
/// The state machine of the report saga (spec/references/10-report-saga.md §3). It has no I/O: each
/// method takes a reply from another service and moves the saga, or refuses because the saga isn't
/// waiting for that reply (a second copy of a message, or a reply after a withdrawal). The handlers
/// in the application layer apply the result and send the next command.
/// </summary>
public sealed class ReportSaga : Entity<Guid>
{
    private readonly List<SagaStep> _history = [];

    private ReportSaga() { } // EF Core

    /// <summary>The saga's id is its report's.</summary>
    public Guid ReportId => Id;
    public SagaState State { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public IReadOnlyList<SagaStep> History => _history;

    /// <summary>Step 1: the report is stored, and posts-service is asked whether the post is by the reported user.</summary>
    public static ReportSaga Start(Guid reportId, DateTime now) =>
        new() { Id = reportId, State = SagaState.ValidatingPost, UpdatedAt = now };

    /// <summary>The post is by the reported user: on to moderation.</summary>
    public bool PostValidated(DateTime now) => Move(SagaState.ValidatingPost, SagaState.AssessingContent, nameof(PostValidated), now);

    /// <summary>The report doesn't point at a post by the reported user.</summary>
    public bool PostValidationFailed(DateTime now) => Move(SagaState.ValidatingPost, SagaState.Rejected, nameof(PostValidationFailed), now);

    public bool IsWaitingForVerdict => State is SagaState.AssessingContent;

    /// <summary>The verdict. A violation completes the saga, or leaves it waiting for the block when this report crossed the threshold.</summary>
    public bool Assessed(bool isViolation, bool blockRequested, DateTime now) =>
        Move(SagaState.AssessingContent,
            !isViolation ? SagaState.Rejected : blockRequested ? SagaState.BlockingUser : SagaState.Completed,
            "ReportAssessed", now);

    public bool UserBlocked(DateTime now) => Move(SagaState.BlockingUser, SagaState.Completed, nameof(UserBlocked), now);

    /// <summary>The block this report asked for wasn't applied.</summary>
    public bool UserBlockFailed(DateTime now) => Move(SagaState.BlockingUser, SagaState.Failed, nameof(UserBlockFailed), now);

    /// <summary>The reporter withdrew the report; later replies find the saga cancelled and change nothing.</summary>
    public void Cancel(DateTime now) => Record(SagaState.Cancelled, "Withdrawn", now);

    /// <summary>A reply is acted on only in the state that waits for it.</summary>
    private bool Move(SagaState expected, SagaState next, string trigger, DateTime now)
    {
        if (State != expected) return false;
        Record(next, trigger, now);
        return true;
    }

    private void Record(SagaState next, string trigger, DateTime now)
    {
        _history.Add(new SagaStep(Id, State, next, trigger, now));
        State = next;
        UpdatedAt = now;
    }
}
