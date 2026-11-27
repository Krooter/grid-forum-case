using System.Net;
using System.Net.Http.Json;
using Forum.Contracts;

namespace Reports.Tests;

/// <summary>Requirement 3: spec/features/04-blocking.md.</summary>
[Collection(ReportsCollection.Name)]
public class BlockingTests(ReportsApp app)
{
    private readonly Guid _reported = Guid.NewGuid();

    private async Task<List<Guid>> AcceptedReportsFromAsync(int reporters)
    {
        var reports = new List<Guid>();
        for (var i = 0; i < reporters; i++) reports.Add(await app.AcceptedAsync(Guid.NewGuid(), _reported));
        return reports;
    }

    [Fact]
    public async Task Four_accepted_reports_do_not_block()
    {
        await AcceptedReportsFromAsync(4);

        Assert.Equal(4, await app.AcceptedReportsAsync(_reported));
        Assert.Empty(await app.BlockCommandsAsync(_reported));
    }

    [Fact]
    public async Task The_fifth_accepted_report_from_a_different_user_asks_users_service_to_block_the_account()
    {
        var reports = await AcceptedReportsFromAsync(5);

        var block = Assert.Single(await app.BlockCommandsAsync(_reported));
        Assert.Equal(_reported, block.UserId);
        Assert.Equal(reports[4], block.ReportId);
        Assert.Equal("5 accepted reports", block.Reason);
        Assert.Equal("BlockingUser", await app.SagaStateAsync(reports[4]));
        Assert.Equal("Completed", await app.SagaStateAsync(reports[3]));

        var reportedUser = (await app.ReportedUserAsync(_reported))!.Value;
        Assert.Equal(5, reportedUser.GetProperty("acceptedReports").GetInt32());
        Assert.Equal(5, reportedUser.GetProperty("threshold").GetInt32());
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, reportedUser.GetProperty("blockRequestedAt").ValueKind);
    }

    [Fact]
    public async Task Five_reports_by_the_same_user_are_one_report_and_do_not_block()
    {
        var reporter = Guid.NewGuid();
        await app.AcceptedAsync(reporter, _reported);

        for (var attempt = 0; attempt < 4; attempt++)
            Assert.Equal(HttpStatusCode.Conflict, (await app.FileAsync(reporter, _reported)).StatusCode);

        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
        Assert.Empty(await app.BlockCommandsAsync(_reported));
    }

    [Fact]
    public async Task Only_accepted_reports_count_towards_the_threshold()
    {
        await AcceptedReportsFromAsync(4);

        // Three more reporters, none of them valid: pending, wrong post, no rule broken.
        await app.FiledAsync(Guid.NewGuid(), _reported);
        var wrongPost = await app.FiledAsync(Guid.NewGuid(), _reported);
        await app.Service.DeliverAsync(new PostValidationFailed(wrongPost, Guid.NewGuid(), "post-not-by-reported-user"));
        var harmless = await app.FiledAsync(Guid.NewGuid(), _reported);
        await app.Service.DeliverAsync(new PostValidated(harmless, Guid.NewGuid(), "t", "c"));
        await app.Service.DeliverAsync(new ReportAssessed(harmless, false, null, "No rule broken", "keywords"));

        Assert.Equal(4, await app.AcceptedReportsAsync(_reported));
        Assert.Empty(await app.BlockCommandsAsync(_reported));
    }

    [Fact]
    public async Task The_block_is_asked_for_once_however_many_reports_follow()
    {
        await AcceptedReportsFromAsync(7);

        Assert.Single(await app.BlockCommandsAsync(_reported));
        Assert.Equal(7, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task Reports_accepted_at_the_same_moment_are_all_counted_and_block_once()
    {
        // Eight sagas reach "accepted" together. Without the row lock two of them could each
        // count four and neither would block, or both would.
        var reports = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            var report = await app.FiledAsync(Guid.NewGuid(), _reported);
            await app.Service.DeliverAsync(new PostValidated(report, Guid.NewGuid(), "t", "Buy now"));
            reports.Add(report);
        }

        await Task.WhenAll(reports.Select(report =>
            app.Service.DeliverAsync(new ReportAssessed(report, true, "R2-spam", "spam", "keywords"))));

        Assert.Equal(8, await app.AcceptedReportsAsync(_reported));
        Assert.Single(await app.BlockCommandsAsync(_reported));
    }

    [Fact]
    public async Task When_users_service_confirms_the_block_the_saga_completes_and_the_user_cannot_be_reported_or_report()
    {
        var reports = await AcceptedReportsFromAsync(5);

        await app.Service.DeliverAsync(new UserBlocked(_reported, "5 accepted reports", DateTimeOffset.UtcNow));

        Assert.Equal("Completed", await app.SagaStateAsync(reports[4]));
        var reportedUser = (await app.ReportedUserAsync(_reported))!.Value;
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, reportedUser.GetProperty("blockedAt").ValueKind);

        var newReport = await app.FileAsync(Guid.NewGuid(), _reported);
        Assert.Equal(HttpStatusCode.Conflict, newReport.StatusCode);
        Assert.Equal("user-already-blocked", await ReportsApp.ErrorCodeAsync(newReport));

        var byBlockedUser = await app.FileAsync(_reported, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, byBlockedUser.StatusCode);
        Assert.Equal("account-blocked", await ReportsApp.ErrorCodeAsync(byBlockedUser));
    }

    [Fact]
    public async Task A_report_cannot_be_withdrawn_once_the_block_has_been_requested()
    {
        var reporter = Guid.NewGuid();
        var report = await app.AcceptedAsync(reporter, _reported);
        await AcceptedReportsFromAsync(4);

        var response = await app.Service.ClientFor(reporter).DeleteAsync($"/reports/{report}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("block-in-progress", await ReportsApp.ErrorCodeAsync(response));
        Assert.Equal(5, await app.AcceptedReportsAsync(_reported));
    }

    [Fact]
    public async Task A_block_that_fails_is_compensated_and_asked_for_again_by_the_next_accepted_report()
    {
        var reports = await AcceptedReportsFromAsync(5);

        await app.Service.DeliverAsync(new UserBlockFailed(_reported, reports[4], "protected-account"));

        Assert.Equal("Failed", await app.SagaStateAsync(reports[4]));
        Assert.Equal("Accepted", await app.StatusAsync(reports[4])); // the report was valid; it stays
        var reportedUser = (await app.ReportedUserAsync(_reported))!.Value;
        Assert.Equal(System.Text.Json.JsonValueKind.Null, reportedUser.GetProperty("blockRequestedAt").ValueKind);
        Assert.Equal("protected-account", reportedUser.GetProperty("blockFailure").GetString());

        await app.AcceptedAsync(Guid.NewGuid(), _reported);

        Assert.Equal(2, (await app.BlockCommandsAsync(_reported)).Count);
    }

    [Fact]
    public async Task Unblocking_resolves_the_reports_and_starts_the_count_again()
    {
        var reporter = Guid.NewGuid();
        var report = await app.AcceptedAsync(reporter, _reported);
        await AcceptedReportsFromAsync(4);
        await app.Service.DeliverAsync(new UserBlocked(_reported, "5 accepted reports", DateTimeOffset.UtcNow));

        await app.Service.DeliverAsync(new UserUnblocked(_reported, DateTimeOffset.UtcNow));

        Assert.Equal("Resolved", await app.StatusAsync(report));
        var reportedUser = (await app.ReportedUserAsync(_reported))!.Value;
        Assert.Equal(0, reportedUser.GetProperty("acceptedReports").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, reportedUser.GetProperty("blockedAt").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, reportedUser.GetProperty("blockRequestedAt").ValueKind);

        // The same reporter can report the user again, and it counts from one.
        await app.AcceptedAsync(reporter, _reported);
        Assert.Equal(1, await app.AcceptedReportsAsync(_reported));
        Assert.Single(await app.BlockCommandsAsync(_reported)); // still only the first block
    }

    [Fact]
    public async Task The_threshold_is_configuration()
    {
        await using var service = new Forum.Testing.ServiceFactory<Program, Reports.Infrastructure.ReportsDbContext>(app.ConnectionString, ("Reports:BlockThreshold", "2"));

        for (var i = 0; i < 2; i++)
        {
            var response = await service.ClientFor(Guid.NewGuid()).PostAsJsonAsync(
                "/reports", new { reportedUserId = _reported, postId = Guid.NewGuid(), reason = "spam" });
            var report = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
            await service.DeliverAsync(new PostValidated(report, Guid.NewGuid(), "t", "Buy now"));
            await service.DeliverAsync(new ReportAssessed(report, true, "R2-spam", "spam", "keywords"));
        }

        var block = Assert.Single(await app.BlockCommandsAsync(_reported));
        Assert.Equal("2 accepted reports", block.Reason);
    }
}
