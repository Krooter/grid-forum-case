using Reports.Domain;

namespace Reports.Tests;

/// <summary>
/// The domain's rules, with no database and no broker: the saga's state machine
/// (spec/references/10-report-saga.md §3), the threshold (04 §1 and §2) and a report's statuses.
/// </summary>
public class ReportSagaTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

    private static ReportSaga SagaIn(SagaState state)
    {
        var saga = ReportSaga.Start(Guid.NewGuid(), Now);
        switch (state)
        {
            case SagaState.ValidatingPost: break;
            case SagaState.AssessingContent: saga.PostValidated(Now); break;
            case SagaState.Rejected: saga.PostValidationFailed(Now); break;
            case SagaState.Completed: saga.PostValidated(Now); saga.Assessed(true, false, Now); break;
            case SagaState.BlockingUser: saga.PostValidated(Now); saga.Assessed(true, true, Now); break;
            case SagaState.Failed: saga.PostValidated(Now); saga.Assessed(true, true, Now); saga.UserBlockFailed(Now); break;
            case SagaState.Cancelled: saga.Cancel(Now); break;
        }
        Assert.Equal(state, saga.State);
        return saga;
    }

    [Fact]
    public void A_new_saga_waits_for_posts_service()
    {
        var saga = ReportSaga.Start(Guid.NewGuid(), Now);

        Assert.Equal(SagaState.ValidatingPost, saga.State);
        Assert.Empty(saga.History);
    }

    [Fact]
    public void A_validated_post_moves_the_saga_on_to_moderation()
    {
        var saga = SagaIn(SagaState.ValidatingPost);

        Assert.True(saga.PostValidated(Now));
        Assert.Equal(SagaState.AssessingContent, saga.State);
        Assert.True(saga.IsWaitingForVerdict);
    }

    [Fact]
    public void A_post_that_is_not_by_the_reported_user_rejects_the_saga()
    {
        var saga = SagaIn(SagaState.ValidatingPost);

        Assert.True(saga.PostValidationFailed(Now));
        Assert.Equal(SagaState.Rejected, saga.State);
    }

    [Theory]
    [InlineData(true, false, SagaState.Completed)]     // a violation, below the threshold
    [InlineData(true, true, SagaState.BlockingUser)]   // a violation that crossed the threshold
    [InlineData(false, false, SagaState.Rejected)]     // no rule broken
    public void A_verdict_completes_rejects_or_waits_for_the_block(bool isViolation, bool blockRequested, SagaState expected)
    {
        var saga = SagaIn(SagaState.AssessingContent);

        Assert.True(saga.Assessed(isViolation, blockRequested, Now));
        Assert.Equal(expected, saga.State);
    }

    [Theory]
    [InlineData(SagaState.AssessingContent)]
    [InlineData(SagaState.BlockingUser)]
    [InlineData(SagaState.Completed)]
    [InlineData(SagaState.Rejected)]
    [InlineData(SagaState.Failed)]
    [InlineData(SagaState.Cancelled)]
    public void A_post_reply_is_ignored_unless_the_saga_is_validating_the_post(SagaState state)
    {
        var saga = SagaIn(state);

        Assert.False(saga.PostValidated(Now));
        Assert.False(saga.PostValidationFailed(Now));
        Assert.Equal(state, saga.State);
    }

    [Theory]
    [InlineData(SagaState.ValidatingPost)]
    [InlineData(SagaState.BlockingUser)]
    [InlineData(SagaState.Completed)]
    [InlineData(SagaState.Rejected)]
    [InlineData(SagaState.Failed)]
    [InlineData(SagaState.Cancelled)]
    public void A_verdict_is_ignored_unless_the_saga_is_assessing_the_content(SagaState state)
    {
        var saga = SagaIn(state);

        Assert.False(saga.IsWaitingForVerdict);
        Assert.False(saga.Assessed(true, false, Now));
        Assert.Equal(state, saga.State);
    }

    [Fact]
    public void The_block_reply_ends_the_saga_that_waits_for_it_and_no_other()
    {
        var blocked = SagaIn(SagaState.BlockingUser);
        var failed = SagaIn(SagaState.BlockingUser);
        var completed = SagaIn(SagaState.Completed);

        Assert.True(blocked.UserBlocked(Now));
        Assert.True(failed.UserBlockFailed(Now));
        Assert.False(completed.UserBlocked(Now));
        Assert.False(completed.UserBlockFailed(Now));

        Assert.Equal(SagaState.Completed, blocked.State);
        Assert.Equal(SagaState.Failed, failed.State);
    }

    [Fact]
    public void The_saga_records_each_transition()
    {
        var saga = SagaIn(SagaState.BlockingUser);
        saga.UserBlocked(Now);

        Assert.Equal(
            ["ValidatingPost -> AssessingContent on PostValidated", "AssessingContent -> BlockingUser on ReportAssessed", "BlockingUser -> Completed on UserBlocked"],
            saga.History.Select(step => $"{step.From} -> {step.To} on {step.Trigger}"));
    }

    // ── the threshold ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(4, 5, false, false)] // below the threshold
    [InlineData(5, 5, false, true)]  // the fifth report blocks
    [InlineData(6, 5, false, true)]  // above it, and nobody has asked yet (a block that failed earlier)
    [InlineData(5, 5, true, false)]  // asked already: not twice
    [InlineData(9, 5, true, false)]
    [InlineData(3, 3, false, true)]  // the threshold is configuration
    public void The_block_is_due_at_the_threshold_and_asked_for_once(int accepted, int threshold, bool alreadyRequested, bool expected)
    {
        var user = ReportedUser.For(Guid.NewGuid(), Now);
        if (alreadyRequested) user.RequestBlock(Now);

        user.Recount(accepted, Now);

        Assert.Equal(expected, user.IsBlockDue(threshold));
    }

    [Fact]
    public void A_failed_block_takes_the_request_back_and_an_unblock_starts_again()
    {
        var user = ReportedUser.For(Guid.NewGuid(), Now);
        user.Recount(5, Now);
        user.RequestBlock(Now);
        Assert.Equal("5 accepted reports", user.BlockReason);

        user.BlockFailed("protected-account", Now);
        Assert.False(user.BlockInProgress);
        Assert.Equal("protected-account", user.BlockFailure);
        Assert.True(user.IsBlockDue(5));

        user.RequestBlock(Now);
        user.Blocked(Now);
        Assert.True(user.IsBlocked);

        user.Unblocked(Now);
        Assert.False(user.IsBlocked);
        Assert.False(user.BlockInProgress);
        Assert.Equal(0, user.AcceptedReports);
    }

    // ── a report ─────────────────────────────────────────────────────────────

    [Fact]
    public void A_report_cannot_be_on_oneself_or_without_a_reason()
    {
        var user = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => Report.File(user, user, Guid.NewGuid(), "spam", Now));
        Assert.Throws<ArgumentException>(() => Report.File(user, Guid.NewGuid(), Guid.NewGuid(), "", Now));
        Assert.Throws<ArgumentException>(() => Report.File(user, Guid.NewGuid(), Guid.NewGuid(), new string('x', 1001), Now));
    }

    [Fact]
    public void Only_a_live_report_can_be_withdrawn()
    {
        Report New() => Report.File(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "spam", Now);

        var pending = New();
        var accepted = New(); accepted.Accept(Now);
        var rejected = New(); rejected.Reject(Report.NoViolation, Now);
        var resolved = New(); resolved.Accept(Now); resolved.Resolve(Now);

        Assert.True(pending.IsLive);
        Assert.True(accepted.IsLive);
        Assert.False(rejected.IsLive);
        Assert.False(resolved.IsLive);

        pending.Withdraw(Now);
        Assert.Equal(ReportStatus.Withdrawn, pending.Status);
        Assert.Throws<InvalidOperationException>(() => rejected.Withdraw(Now));
        Assert.Throws<InvalidOperationException>(() => pending.Withdraw(Now));
    }
}
