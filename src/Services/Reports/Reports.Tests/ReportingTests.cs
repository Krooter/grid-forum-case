using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;

namespace Reports.Tests;

/// <summary>Requirements 1 and 2: spec/features/03-reporting.md.</summary>
[Collection(ReportsCollection.Name)]
public class ReportingTests(ReportsApp app)
{
    private readonly Guid _reporter = Guid.NewGuid();
    private readonly Guid _reported = Guid.NewGuid();

    // ── filing ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Filing_a_report_stores_it_as_pending_and_asks_posts_service_to_validate_the_post()
    {
        var post = Guid.NewGuid();

        var response = await app.FileAsync(_reporter, _reported, post, "Advertising in every thread");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = report.GetProperty("id").GetGuid();
        Assert.Equal($"/reports/{id}", response.Headers.Location?.ToString());
        Assert.Equal("Pending", report.GetProperty("status").GetString());
        Assert.Equal(_reporter, report.GetProperty("reporterId").GetGuid());
        Assert.Equal(_reported, report.GetProperty("reportedUserId").GetGuid());
        Assert.Equal(post, report.GetProperty("postId").GetGuid());
        Assert.Equal("Advertising in every thread", report.GetProperty("reason").GetString());

        Assert.Contains(new ValidatePost(id, post, _reported), await app.Service.OutboxAsync<ValidatePost>());
        Assert.Equal("ValidatingPost", await app.SagaStateAsync(id));
    }

    [Fact]
    public async Task A_report_needs_a_logged_in_user()
    {
        var response = await app.Service.Anonymous().PostAsJsonAsync(
            "/reports", new { reportedUserId = _reported, postId = Guid.NewGuid(), reason = "spam" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_report_needs_a_reason(string reason)
    {
        var response = await app.FileAsync(_reporter, _reported, reason: reason);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-report", await ReportsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_reason_the_database_cannot_store_is_refused_as_invalid()
    {
        var response = await app.FileAsync(_reporter, _reported, reason: "spam\0spam");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-report", await ReportsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_report_needs_a_post()
    {
        var response = await app.Service.ClientFor(_reporter).PostAsJsonAsync(
            "/reports", new { reportedUserId = _reported, reason = "spam" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-report", await ReportsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_user_cannot_report_themself()
    {
        var response = await app.FileAsync(_reporter, _reporter);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("cannot-report-self", await ReportsApp.ErrorCodeAsync(response));
    }

    // ── requirement 1: one report per reported user ──────────────────────────

    [Fact]
    public async Task A_second_report_on_the_same_user_is_refused_whatever_the_post()
    {
        var first = await app.FiledAsync(_reporter, _reported, post: Guid.NewGuid());

        var second = await app.FileAsync(_reporter, _reported, post: Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("duplicate-report", problem.GetProperty("code").GetString());
        Assert.Equal(first, problem.GetProperty("details").GetProperty("reportId").GetGuid());
        Assert.Single(await ReportsOnAsync(_reported));
    }

    [Fact]
    public async Task A_duplicate_report_does_not_increase_the_count()
    {
        await app.AcceptedAsync(_reporter, _reported);
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var duplicate = await app.FileAsync(_reporter, _reported, post: Guid.NewGuid());
            Assert.Equal("duplicate-report", await ReportsApp.ErrorCodeAsync(duplicate));
        }

        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
        Assert.Single(await ReportsOnAsync(_reported));
    }

    [Fact]
    public async Task Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => app.FileAsync(_reporter, _reported, post: Guid.NewGuid())));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Accepted);
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await ReportsOnAsync(_reported));
    }

    [Fact]
    public async Task The_same_user_can_be_reported_by_others_and_the_reporter_can_report_others()
    {
        await app.FiledAsync(_reporter, _reported);

        Assert.Equal(HttpStatusCode.Accepted, (await app.FileAsync(Guid.NewGuid(), _reported)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await app.FileAsync(_reporter, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task A_rejected_report_frees_the_reporter_to_report_that_user_about_another_post()
    {
        var post = Guid.NewGuid();
        var rejected = await app.FiledAsync(_reporter, _reported, post);
        await app.Service.DeliverAsync(new PostValidationFailed(rejected, post, "post-not-by-reported-user"));
        Assert.Equal("Rejected", await app.StatusAsync(rejected));

        var samePost = await app.FileAsync(_reporter, _reported, post);
        var otherPost = await app.FileAsync(_reporter, _reported, Guid.NewGuid());

        Assert.Equal("post-already-reported", await ReportsApp.ErrorCodeAsync(samePost));
        Assert.Equal(HttpStatusCode.Accepted, otherPost.StatusCode);
    }

    // ── requirement 2 and the saga: the post and the verdict ─────────────────

    [Fact]
    public async Task A_post_by_the_reported_user_goes_on_to_moderation()
    {
        var post = Guid.NewGuid();
        var report = await app.FiledAsync(_reporter, _reported, post);

        await app.Service.DeliverAsync(new PostValidated(report, post, "Great deal", "Buy now!"));

        Assert.Equal("AssessingContent", await app.SagaStateAsync(report));
        Assert.Equal("Pending", await app.StatusAsync(report));
        Assert.Contains(
            new AssessReport(report, post, "Great deal", "Buy now!", "This post breaks the rules"),
            await app.Service.OutboxAsync<AssessReport>());
    }

    [Theory]
    [InlineData("post-not-found")]
    [InlineData("post-not-by-reported-user")]
    public async Task A_report_that_does_not_point_at_a_post_by_the_reported_user_is_rejected(string reason)
    {
        var post = Guid.NewGuid();
        var report = await app.FiledAsync(_reporter, _reported, post);

        await app.Service.DeliverAsync(new PostValidationFailed(report, post, reason));

        var stored = await app.ReportAsync(report);
        Assert.Equal("Rejected", stored.GetProperty("status").GetString());
        Assert.Equal(reason, stored.GetProperty("rejectionReason").GetString());
        Assert.Equal("Rejected", stored.GetProperty("saga").GetProperty("state").GetString());
        Assert.Equal(0, await app.AcceptedReportsAsync(_reported));
        Assert.DoesNotContain(await app.Service.OutboxAsync<AssessReport>(), command => command.ReportId == report);
    }

    [Fact]
    public async Task A_report_assessed_as_a_violation_is_accepted_and_counts()
    {
        var report = await app.FiledAsync(_reporter, _reported);

        await app.AcceptAsync(report);

        Assert.Equal("Accepted", await app.StatusAsync(report));
        Assert.Equal("Completed", await app.SagaStateAsync(report));
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task A_report_assessed_as_no_violation_is_rejected_and_does_not_count()
    {
        var report = await app.FiledAsync(_reporter, _reported);
        await app.Service.DeliverAsync(new PostValidated(report, Guid.NewGuid(), "Tempo", "Too fast for my taste"));

        await app.Service.DeliverAsync(new ReportAssessed(report, false, null, "No rule broken", "keywords"));

        var stored = await app.ReportAsync(report);
        Assert.Equal("Rejected", stored.GetProperty("status").GetString());
        Assert.Equal("no-violation", stored.GetProperty("rejectionReason").GetString());
        Assert.Equal(0, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task The_saga_records_each_step_it_took()
    {
        var report = await app.AcceptedAsync(_reporter, _reported);

        var history = (await app.ReportAsync(report)).GetProperty("saga").GetProperty("history").EnumerateArray()
            .Select(step => $"{step.GetProperty("from").GetString()} -> {step.GetProperty("to").GetString()} on {step.GetProperty("trigger").GetString()}");

        Assert.Equal(
            ["ValidatingPost -> AssessingContent on PostValidated", "AssessingContent -> Completed on ReportAssessed"],
            history);
    }

    // ── messages delivered twice ─────────────────────────────────────────────

    [Fact]
    public async Task A_message_delivered_twice_is_handled_once()
    {
        var report = await app.FiledAsync(_reporter, _reported);
        await app.Service.DeliverAsync(new PostValidated(report, Guid.NewGuid(), "t", "c"));
        var verdict = new ReportAssessed(report, true, "R2-spam", "spam", "keywords");
        var messageId = Guid.NewGuid();

        var first = await app.Service.DeliverAsync(verdict, messageId);
        var redelivery = await app.Service.DeliverAsync(verdict, messageId);

        Assert.True(first);
        Assert.False(redelivery); // the inbox dropped it
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task A_second_copy_of_a_reply_with_a_new_message_id_changes_nothing()
    {
        var report = await app.AcceptedAsync(_reporter, _reported);

        // Not caught by the inbox (the id is new); the saga isn't waiting for it any more.
        await app.Service.DeliverAsync(new ReportAssessed(report, false, null, "changed my mind", "keywords"));
        await app.Service.DeliverAsync(new PostValidationFailed(report, Guid.NewGuid(), "post-not-found"));

        Assert.Equal("Accepted", await app.StatusAsync(report));
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
    }

    // ── reading and withdrawing ──────────────────────────────────────────────

    [Fact]
    public async Task A_report_is_visible_to_its_reporter_and_to_support_only()
    {
        var report = await app.FiledAsync(_reporter, _reported);

        Assert.Equal(HttpStatusCode.OK, (await app.Service.ClientFor(_reporter).GetAsync($"/reports/{report}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Service.SupportClient().GetAsync($"/reports/{report}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Service.ClientFor(_reported).GetAsync($"/reports/{report}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Service.ClientFor(_reporter).GetAsync("/reports")).StatusCode);

        var mine = await app.Service.ClientFor(_reporter).GetFromJsonAsync<JsonElement>("/reports/mine");
        Assert.Equal(report, Assert.Single(mine.EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Withdrawing_an_accepted_report_takes_it_out_of_the_count_and_frees_the_slot()
    {
        var report = await app.AcceptedAsync(_reporter, _reported);
        await app.AcceptedAsync(Guid.NewGuid(), _reported);
        Assert.Equal(2, await app.AcceptedReportsAsync(_reported));

        var response = await app.Service.ClientFor(_reporter).DeleteAsync($"/reports/{report}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Withdrawn", await app.StatusAsync(report));
        Assert.Equal("Cancelled", await app.SagaStateAsync(report));
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
        Assert.Equal(HttpStatusCode.Accepted, (await app.FileAsync(_reporter, _reported)).StatusCode);
    }

    [Fact]
    public async Task A_reply_that_arrives_after_a_withdrawal_changes_nothing()
    {
        var report = await app.FiledAsync(_reporter, _reported);
        await app.Service.DeliverAsync(new PostValidated(report, Guid.NewGuid(), "t", "c"));
        await app.Service.ClientFor(_reporter).DeleteAsync($"/reports/{report}");

        await app.Service.DeliverAsync(new ReportAssessed(report, true, "R2-spam", "spam", "keywords"));

        Assert.Equal("Withdrawn", await app.StatusAsync(report));
        Assert.Equal(0, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task Only_the_reporter_can_withdraw_and_only_a_live_report()
    {
        var report = await app.FiledAsync(_reporter, _reported);
        await app.Service.DeliverAsync(new PostValidationFailed(report, Guid.NewGuid(), "post-not-found"));

        var bySomeoneElse = await app.Service.ClientFor(Guid.NewGuid()).DeleteAsync($"/reports/{report}");
        var rejectedReport = await app.Service.ClientFor(_reporter).DeleteAsync($"/reports/{report}");

        Assert.Equal(HttpStatusCode.NotFound, bySomeoneElse.StatusCode);
        Assert.Equal("report-closed", await ReportsApp.ErrorCodeAsync(rejectedReport));
    }

    private async Task<List<JsonElement>> ReportsOnAsync(Guid reportedUser) =>
        (await app.Service.SupportClient().GetFromJsonAsync<JsonElement>($"/reports?reportedUserId={reportedUser}")).EnumerateArray().ToList();
}
