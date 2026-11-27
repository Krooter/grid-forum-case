using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Microsoft.EntityFrameworkCore;

namespace Moderation.Tests;

/// <summary>
/// Assessing a report with the keyword assessor and the seeded rules, and the stored assessments:
/// spec/features/05-moderation.md §2 to §4, step 3 of spec/references/10-report-saga.md §2.
/// </summary>
[Collection(ModerationCollection.Name)]
public class AssessReportTests(ModerationApp app)
{
    // ── the two reports of 05 §4 ─────────────────────────────────────────────

    [Fact]
    public async Task A_post_that_breaks_a_rule_is_assessed_as_a_violation_of_that_rule()
    {
        var reportId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        var handled = await app.Service.DeliverAsync(new AssessReport(reportId, postId, "Great deal", SeededRules.SpamPost, "spam"));

        Assert.True(handled);
        var reply = Assert.Single(await app.RepliesAsync(reportId));
        Assert.True(reply.IsViolation);
        Assert.Equal("R2-spam", reply.RuleCode);
        Assert.Equal("keywords", reply.Assessor);
        Assert.Contains("\"buy now\"", reply.Rationale);

        var stored = (await app.AssessmentAsync(reportId))!.Value;
        Assert.Equal(reportId, stored.GetProperty("reportId").GetGuid());
        Assert.Equal(postId, stored.GetProperty("postId").GetGuid());
        Assert.True(stored.GetProperty("isViolation").GetBoolean());
        Assert.Equal("R2-spam", stored.GetProperty("ruleCode").GetString());
        Assert.Equal(reply.Rationale, stored.GetProperty("rationale").GetString());
        Assert.Equal("keywords", stored.GetProperty("assessor").GetString());
        Assert.InRange(stored.GetProperty("assessedAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task A_post_that_breaks_no_rule_is_assessed_as_no_violation_whatever_the_reason_says()
    {
        var reportId = await app.AssessAsync("Second movement", SeededRules.CleanPost, "I don't like this user");

        var reply = Assert.Single(await app.RepliesAsync(reportId));
        Assert.Equal(new ReportAssessed(reportId, false, null, reply.Rationale, "keywords"), reply);
        Assert.NotEmpty(reply.Rationale);

        var stored = (await app.AssessmentAsync(reportId))!.Value;
        Assert.False(stored.GetProperty("isViolation").GetBoolean());
        Assert.Equal(JsonValueKind.Null, stored.GetProperty("ruleCode").ValueKind);
        Assert.Equal("keywords", stored.GetProperty("assessor").GetString());
    }

    [Fact]
    public async Task A_reason_full_of_keywords_does_not_make_a_clean_post_a_violation()
    {
        var reportId = await app.AssessAsync("Second movement", SeededRules.CleanPost, "Spam! Buy now, free money. This idiot said: I will hurt you");

        Assert.False(Assert.Single(await app.RepliesAsync(reportId)).IsViolation);
    }

    [Fact]
    public async Task A_keyword_in_the_title_alone_is_a_violation()
    {
        var reportId = await app.AssessAsync("LIMITED OFFER", "Nothing else to say.");

        Assert.Equal("R2-spam", Assert.Single(await app.RepliesAsync(reportId)).RuleCode);
    }

    [Fact]
    public async Task Of_several_rules_broken_the_first_by_code_is_the_one_reported()
    {
        var reportId = await app.AssessAsync("Offer", "Click here or I'll find you, loser.");

        Assert.Equal("R1-harassment", Assert.Single(await app.RepliesAsync(reportId)).RuleCode);
    }

    [Fact]
    public async Task The_reply_travels_with_the_report_as_its_correlation_id()
    {
        var reportId = Guid.NewGuid();

        // The command arrives with some other correlation id; the reply is still about the report.
        await app.Service.DeliverAsync(new AssessReport(reportId, Guid.NewGuid(), "t", "c", "r"), correlationId: Guid.NewGuid());

        var row = Assert.Single(
            await app.Service.OutboxRowsAsync<ReportAssessed>(),
            row => ((ReportAssessed)MessageJson.Deserialize(row.Payload, typeof(ReportAssessed))).ReportId == reportId);
        Assert.Equal(reportId, row.CorrelationId);
    }

    // ── one assessment per report ────────────────────────────────────────────

    [Fact]
    public async Task A_command_delivered_twice_gives_one_assessment_and_one_reply()
    {
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam");
        var messageId = Guid.NewGuid();

        var first = await app.Service.DeliverAsync(command, messageId);
        var redelivery = await app.Service.DeliverAsync(command, messageId);

        Assert.True(first);
        Assert.False(redelivery); // the inbox dropped it
        Assert.Single(await app.RepliesAsync(command.ReportId));
        Assert.Equal(1, await AssessmentRowsAsync(command.ReportId));
    }

    [Fact]
    public async Task A_second_copy_of_the_command_with_a_new_message_id_changes_nothing()
    {
        var reportId = Guid.NewGuid();
        await app.Service.DeliverAsync(new AssessReport(reportId, Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam"));
        var before = (await app.AssessmentAsync(reportId))!.Value.GetRawText();

        // Not caught by the inbox (the id is new), and it would be judged differently: the
        // report has its assessment, and that is the one that stands.
        await app.Service.DeliverAsync(new AssessReport(reportId, Guid.NewGuid(), "Tempo", SeededRules.CleanPost, "spam"));

        Assert.Equal(before, (await app.AssessmentAsync(reportId))!.Value.GetRawText());
        Assert.True(Assert.Single(await app.RepliesAsync(reportId)).IsViolation);
        Assert.Equal(1, await AssessmentRowsAsync(reportId));
    }

    [Fact]
    public async Task Of_many_copies_of_the_command_handled_at_the_same_moment_one_is_stored_and_one_reply_is_sent()
    {
        // Every copy has its own message id, so the inbox lets them all through; the primary key
        // of the assessment is what keeps it to one (C-05).
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam");

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => app.Service.DeliverAsync(command)));

        Assert.Single(await app.RepliesAsync(command.ReportId));
        Assert.Equal(1, await AssessmentRowsAsync(command.ReportId));
    }

    [Fact]
    public async Task Every_copy_handled_at_the_same_moment_is_acknowledged_and_remembered_in_the_inbox()
    {
        // The copy that loses the race for the assessment's row isn't an error: its transaction
        // goes on without the insert, and commits its inbox row, so it isn't delivered again.
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam");
        var messageIds = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();

        var handled = await Task.WhenAll(messageIds.Select(messageId => app.Service.DeliverAsync(command, messageId)));

        Assert.All(handled, Assert.True);
        Assert.Equal(20, await app.Service.QueryAsync(db => db.Set<InboxMessage>().CountAsync(message => messageIds.Contains(message.MessageId))));
        Assert.Single(await app.RepliesAsync(command.ReportId));
    }

    // ── GET /assessments ─────────────────────────────────────────────────────

    [Fact]
    public async Task Support_sees_the_assessments_newest_first()
    {
        var older = await app.AssessAsync("Great deal", SeededRules.SpamPost);
        var newer = await app.AssessAsync("Second movement", SeededRules.CleanPost);

        var response = await app.Service.SupportClient().GetAsync("/assessments");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var assessments = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var reportIds = assessments.Select(assessment => assessment.GetProperty("reportId").GetGuid()).ToList();
        Assert.True(reportIds.IndexOf(newer) >= 0);
        Assert.True(reportIds.IndexOf(newer) < reportIds.IndexOf(older));
        var times = assessments.Select(assessment => assessment.GetProperty("assessedAt").GetDateTimeOffset()).ToList();
        Assert.Equal(times.OrderByDescending(time => time), times);
    }

    [Fact]
    public async Task Only_support_sees_the_assessments()
    {
        var reportId = await app.AssessAsync("Great deal", SeededRules.SpamPost);

        foreach (var path in new[] { "/assessments", $"/assessments/{reportId}" })
        {
            Assert.Equal(HttpStatusCode.OK, (await app.Service.SupportClient().GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await app.Service.ClientFor(Guid.NewGuid()).GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await app.Service.Anonymous().GetAsync(path)).StatusCode);
        }
    }

    [Fact]
    public async Task A_report_that_was_not_assessed_has_no_assessment()
    {
        var response = await app.Service.SupportClient().GetAsync($"/assessments/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("assessment-not-found", await ModerationApp.ErrorCodeAsync(response));
    }

    private Task<int> AssessmentRowsAsync(Guid reportId) =>
        app.Service.QueryAsync(db => db.Assessments.CountAsync(assessment => assessment.Id == reportId));
}
