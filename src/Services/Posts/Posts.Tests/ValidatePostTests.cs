using Forum.Contracts;

namespace Posts.Tests;

/// <summary>The saga's first question, answered on ValidatePost: spec/features/02-posts.md §5.</summary>
[Collection(PostsCollection.Name)]
public class ValidatePostTests(PostsApp app)
{
    private readonly Guid _report = Guid.NewGuid();
    private readonly Guid _reported = Guid.NewGuid();

    // ── the three rows of the table ──────────────────────────────────────────

    [Fact]
    public async Task A_post_by_the_reported_user_is_validated_with_its_title_and_content()
    {
        var post = await app.CreatedIdAsync(_reported, "Great deal", "Buy now! Free money");

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidated(_report, post, "Great deal", "Buy now! Free money")], await app.ValidatedAsync(_report));
        Assert.Empty(await app.ValidationFailedAsync(_report));
    }

    [Fact]
    public async Task A_post_that_does_not_exist_fails_validation_as_not_found()
    {
        var post = Guid.NewGuid();

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidationFailed(_report, post, "post-not-found")], await app.ValidationFailedAsync(_report));
        Assert.Empty(await app.ValidatedAsync(_report));
    }

    [Fact]
    public async Task A_post_by_another_author_fails_validation_as_not_by_the_reported_user()
    {
        var post = await app.CreatedIdAsync(Guid.NewGuid());

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidationFailed(_report, post, "post-not-by-reported-user")], await app.ValidationFailedAsync(_report));
        Assert.Empty(await app.ValidatedAsync(_report));
    }

    // ── the post's state when the command arrives ────────────────────────────

    [Fact]
    public async Task A_deleted_post_that_is_validated_afterwards_is_not_found()
    {
        var post = await app.CreatedIdAsync(_reported);
        await app.Service.ClientFor(_reported).DeleteAsync($"/posts/{post}");

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidationFailed(_report, post, "post-not-found")], await app.ValidationFailedAsync(_report));
        Assert.Empty(await app.ValidatedAsync(_report));
    }

    [Fact]
    public async Task An_edited_post_is_validated_with_the_title_and_content_it_has_now()
    {
        var post = await app.CreatedIdAsync(_reported, "Old title", "Old content");
        await app.EditAsync(app.Service.ClientFor(_reported), post, "New title", "New content");

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidated(_report, post, "New title", "New content")], await app.ValidatedAsync(_report));
    }

    [Fact]
    public async Task A_blocked_authors_post_is_still_validated()
    {
        // The block hides the post from the list; a report on it that is still on its way goes on.
        var post = await app.CreatedIdAsync(_reported, "Great deal", "Buy now!");
        await app.BlockAsync(_reported);

        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);

        Assert.Equal([new PostValidated(_report, post, "Great deal", "Buy now!")], await app.ValidatedAsync(_report));
    }

    // ── the reply's envelope ─────────────────────────────────────────────────

    [Fact]
    public async Task The_replys_correlation_id_is_the_report()
    {
        var failedReport = Guid.NewGuid();
        var post = await app.CreatedIdAsync(_reported);

        // As the broker delivers it: the envelope's correlation id is the report (11 §1).
        await app.Service.DeliverAsync(new ValidatePost(_report, post, _reported), correlationId: _report);
        // And with an envelope that says otherwise: the reply still belongs to its report.
        await app.Service.DeliverAsync(new ValidatePost(failedReport, Guid.NewGuid(), _reported), correlationId: Guid.NewGuid());

        Assert.Equal([_report], await app.CorrelationIdsAsync(_report));
        Assert.Equal([failedReport], await app.CorrelationIdsAsync(failedReport));
    }

    // ── delivered twice ──────────────────────────────────────────────────────

    [Fact]
    public async Task ValidatePost_delivered_twice_is_answered_once()
    {
        var post = await app.CreatedIdAsync(_reported);
        var command = new ValidatePost(_report, post, _reported);
        var messageId = Guid.NewGuid();

        var first = await app.Service.DeliverAsync(command, messageId, _report);
        var redelivery = await app.Service.DeliverAsync(command, messageId, _report);

        Assert.True(first);
        Assert.False(redelivery); // the inbox dropped it
        Assert.Single(await app.ValidatedAsync(_report));
    }

    [Fact]
    public async Task A_failed_validation_delivered_twice_is_answered_once()
    {
        var command = new ValidatePost(_report, Guid.NewGuid(), _reported);
        var messageId = Guid.NewGuid();

        await app.Service.DeliverAsync(command, messageId, _report);
        await app.Service.DeliverAsync(command, messageId, _report);

        Assert.Single(await app.ValidationFailedAsync(_report));
    }

    [Fact]
    public async Task The_same_ValidatePost_delivered_at_the_same_moment_is_answered_once()
    {
        // Ten deliveries of one message id race for the inbox row; its primary key lets one through.
        var post = await app.CreatedIdAsync(_reported);
        var command = new ValidatePost(_report, post, _reported);
        var messageId = Guid.NewGuid();

        var handled = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => app.Service.DeliverAsync(command, messageId, _report)));

        Assert.Single(handled, wasHandled => wasHandled);
        Assert.Single(await app.ValidatedAsync(_report));
    }

    [Fact]
    public async Task A_second_copy_of_ValidatePost_with_a_new_message_id_gets_the_same_answer_and_changes_nothing()
    {
        // Not caught by the inbox (the id is new). The handler only reads, so the copy is answered
        // the same way; the saga ignores a reply it isn't waiting for (10 §3).
        var created = await app.CreatedAsync(_reported, "Great deal", "Buy now!");
        var post = created.GetProperty("id").GetGuid();
        var command = new ValidatePost(_report, post, _reported);

        await app.Service.DeliverAsync(command, correlationId: _report);
        await app.Service.DeliverAsync(command, correlationId: _report);

        var replies = await app.ValidatedAsync(_report);
        Assert.Equal(2, replies.Count);
        Assert.Equal(replies[0], replies[1]);
        Assert.Equal(created.GetRawText(), (await app.PostAsync(post)).GetRawText());
    }

    // ── a reported reply (02 §5, D-24) ───────────────────────────────────────

    [Fact]
    public async Task A_reply_by_the_reported_user_is_validated_with_Re_and_the_posts_title_and_the_replys_content()
    {
        var post = await app.CreatedIdAsync(Guid.NewGuid(), "Tempo");
        var reply = await app.RepliedIdAsync(_reported, post, "Buy now! Free money");

        await app.Service.DeliverAsync(new ValidatePost(_report, reply, _reported), correlationId: _report);

        Assert.Equal([new PostValidated(_report, reply, "Re: Tempo", "Buy now! Free money")], await app.ValidatedAsync(_report));
        Assert.Empty(await app.ValidationFailedAsync(_report));
    }

    [Fact]
    public async Task A_reply_by_another_author_fails_validation_as_not_by_the_reported_user()
    {
        // The post is the reported user's; the reply isn't. The reply's author is what counts.
        var post = await app.CreatedIdAsync(_reported);
        var reply = await app.RepliedIdAsync(Guid.NewGuid(), post);

        await app.Service.DeliverAsync(new ValidatePost(_report, reply, _reported), correlationId: _report);

        Assert.Equal([new PostValidationFailed(_report, reply, "post-not-by-reported-user")], await app.ValidationFailedAsync(_report));
    }

    [Fact]
    public async Task A_deleted_reply_is_not_found()
    {
        var reply = await app.RepliedIdAsync(_reported, await app.CreatedIdAsync(Guid.NewGuid()));
        await app.Service.ClientFor(_reported).DeleteAsync($"/replies/{reply}");

        await app.Service.DeliverAsync(new ValidatePost(_report, reply, _reported), correlationId: _report);

        Assert.Equal([new PostValidationFailed(_report, reply, "post-not-found")], await app.ValidationFailedAsync(_report));
    }

    [Fact]
    public async Task A_reported_reply_validated_twice_gets_the_same_answer_twice()
    {
        var reply = await app.RepliedIdAsync(_reported, await app.CreatedIdAsync(Guid.NewGuid(), "Tempo"));
        var command = new ValidatePost(_report, reply, _reported);

        await app.Service.DeliverAsync(command, correlationId: _report);
        await app.Service.DeliverAsync(command, correlationId: _report);

        var answers = await app.ValidatedAsync(_report);
        Assert.Equal(2, answers.Count);
        Assert.Equal(answers[0], answers[1]);
    }
}
