using System.Net;
using System.Text.Json;
using static EndToEndTests.ForumClient;

namespace EndToEndTests;

/// <summary>
/// The case's requirements, through the running system: HTTP in through the gateway, RabbitMQ
/// between the services, a database each. Needs the Compose stack and FORUM_E2E=1.
/// </summary>
public class ReportingFlowTests
{
    [E2EFact]
    public async Task Five_different_reporters_block_the_account()
    {
        var support = await SupportAsync();

        // Four reports: accepted, counted, no block.
        var (target, post, reporters, reports) = await ReportedByAsync(4);
        Assert.All(reports, report => Assert.Equal("Accepted", Status(report)));
        var count = await GetAsync(Reports, $"/reported-users/{target.Id}", support);
        Assert.Equal(4, count.GetProperty("acceptedReports").GetInt32());
        Assert.Equal("Active", (await GetAsync(Users, $"/users/{target.Id}", support)).GetProperty("status").GetString());

        // The fifth, from a fifth user, blocks.
        var fifth = await RegisterAsync("reporter");
        var fifthReport = await DecidedReportAsync(fifth, target.Id, post, "Advertising");
        Assert.Equal("Accepted", Status(fifthReport));

        var account = await EventuallyAsync(
            () => GetAsync(Users, $"/users/{target.Id}", support),
            user => user.GetProperty("status").GetString() == "Blocked",
            "the account to be blocked");
        Assert.Equal("5 accepted reports", account.GetProperty("blockedReason").GetString());

        // What blocked means (spec/features/01-accounts.md §4).
        var login = await LoginAsync(target.Username);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("account-blocked", await CodeAsync(login));

        await EventuallyAsync( // posts-service hears of the block through UserBlocked
            () => SendAsync(Posts, HttpMethod.Post, "/posts", target, new { title = "Again", content = "Still here" }),
            response => response.StatusCode == HttpStatusCode.Forbidden,
            "posts-service to refuse the blocked account");
        var listed = await GetAsync(Posts, $"/posts?authorId={target.Id}");
        Assert.Empty(listed.EnumerateArray());
        Assert.True((await GetAsync(Posts, $"/posts/{post}")).GetProperty("authorBlocked").GetBoolean());

        // The saga of the fifth report went through the block and completed.
        var saga = await EventuallyAsync(
            () => GetAsync(Reports, $"/reports/{fifthReport.GetProperty("id").GetGuid()}", support),
            report => SagaState(report) == "Completed",
            "the fifth report's saga to complete");
        var path = saga.GetProperty("saga").GetProperty("history").EnumerateArray().Select(step => step.GetProperty("to").GetString());
        Assert.Equal(["AssessingContent", "BlockingUser", "Completed"], path);

        // And the blocked user can't be reported again, or report.
        var sixth = await ReportAsync(await RegisterAsync("reporter"), target.Id, post);
        Assert.Equal("user-already-blocked", await CodeAsync(sixth));
        var byBlocked = await ReportAsync(target, reporters[0].Id, Guid.NewGuid());
        Assert.Equal("account-blocked", await CodeAsync(byBlocked));
    }

    [E2EFact]
    public async Task A_duplicate_report_is_refused_and_does_not_increase_the_count()
    {
        var support = await SupportAsync();
        var target = await RegisterAsync("target");
        var firstPost = await PostAsync(target, SpamTitle, SpamContent);
        var secondPost = await PostAsync(target, "Promo code inside", "Use my promo code, buy now");
        var reporter = await RegisterAsync("reporter");

        var first = await DecidedReportAsync(reporter, target.Id, firstPost);
        Assert.Equal("Accepted", Status(first));

        // The same reporter, the same user: another post, the same post, any number of times.
        foreach (var post in new[] { secondPost, firstPost, secondPost })
        {
            var duplicate = await ReportAsync(reporter, target.Id, post);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            var problem = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("duplicate-report", problem.GetProperty("code").GetString());
            Assert.Equal(first.GetProperty("id").GetGuid(), problem.GetProperty("details").GetProperty("reportId").GetGuid());
        }

        var count = await GetAsync(Reports, $"/reported-users/{target.Id}", support);
        Assert.Equal(1, count.GetProperty("acceptedReports").GetInt32());
        Assert.Single((await GetAsync(Reports, $"/reports?reportedUserId={target.Id}", support)).EnumerateArray());
        Assert.Equal("Active", (await GetAsync(Users, $"/users/{target.Id}", support)).GetProperty("status").GetString());
    }

    [E2EFact]
    public async Task A_report_must_name_a_post_by_the_reported_user()
    {
        var target = await RegisterAsync("target");
        var someoneElse = await RegisterAsync("other");
        var othersPost = await PostAsync(someoneElse, SpamTitle, SpamContent);
        var reporter = await RegisterAsync("reporter");

        var notTheirs = await DecidedReportAsync(reporter, target.Id, othersPost);
        Assert.Equal("Rejected", Status(notTheirs));
        Assert.Equal("post-not-by-reported-user", notTheirs.GetProperty("rejectionReason").GetString());

        var noSuchPost = await DecidedReportAsync(await RegisterAsync("reporter"), target.Id, Guid.NewGuid());
        Assert.Equal("post-not-found", noSuchPost.GetProperty("rejectionReason").GetString());

        var noReason = await ReportAsync(await RegisterAsync("reporter"), target.Id, othersPost, reason: " ");
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var notLoggedIn = await SendAsync(Reports, HttpMethod.Post, "/reports", account: null,
            new { reportedUserId = target.Id, postId = othersPost, reason = "spam" });
        Assert.Equal(HttpStatusCode.Unauthorized, notLoggedIn.StatusCode);
    }

    [E2EFact]
    public async Task Only_reports_assessed_as_a_violation_count()
    {
        var support = await SupportAsync();
        var target = await RegisterAsync("target");
        var spam = await PostAsync(target, SpamTitle, SpamContent);
        var harmless = await PostAsync(target, HarmlessTitle, HarmlessContent);

        // Accepted: the post breaks a forum rule.
        var accepted = await DecidedReportAsync(await RegisterAsync("reporter"), target.Id, spam, "spam");
        Assert.Equal("Accepted", Status(accepted));
        var verdict = await GetAsync(Moderation, $"/assessments/{accepted.GetProperty("id").GetGuid()}", support);
        Assert.True(verdict.GetProperty("isViolation").GetBoolean());
        Assert.Equal("R2-spam", verdict.GetProperty("ruleCode").GetString());

        // Rejected: the post breaks none, whatever the reporter says about it.
        var rejected = await DecidedReportAsync(await RegisterAsync("reporter"), target.Id, harmless, "I don't like this user");
        Assert.Equal("Rejected", Status(rejected));
        Assert.Equal("no-violation", rejected.GetProperty("rejectionReason").GetString());
        Assert.False((await GetAsync(Moderation, $"/assessments/{rejected.GetProperty("id").GetGuid()}", support)).GetProperty("isViolation").GetBoolean());

        // Five more rejected reports from five more users: still one accepted, and no block.
        for (var i = 0; i < 5; i++)
            Assert.Equal("Rejected", Status(await DecidedReportAsync(await RegisterAsync("reporter"), target.Id, harmless)));

        var count = await GetAsync(Reports, $"/reported-users/{target.Id}", support);
        Assert.Equal(1, count.GetProperty("acceptedReports").GetInt32());
        Assert.Equal("Active", (await GetAsync(Users, $"/users/{target.Id}", support)).GetProperty("status").GetString());
    }

    [E2EFact]
    public async Task Unblocking_lets_the_user_back_in_and_starts_the_count_again()
    {
        var support = await SupportAsync();
        var (target, post, reporters, _) = await ReportedByAsync(5);
        await EventuallyAsync(
            () => GetAsync(Users, $"/users/{target.Id}", support),
            user => user.GetProperty("status").GetString() == "Blocked",
            "the account to be blocked");
        await EventuallyAsync( // reports-service has heard of the block too
            () => GetAsync(Reports, $"/reported-users/{target.Id}", support),
            row => row.GetProperty("blockedAt").ValueKind != JsonValueKind.Null,
            "reports-service to record the block");

        var unblock = await SendAsync(Users, HttpMethod.Post, $"/users/{target.Id}/unblock", support);
        Assert.Equal(HttpStatusCode.OK, unblock.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(target.Username)).StatusCode);
        var count = await EventuallyAsync(
            () => GetAsync(Reports, $"/reported-users/{target.Id}", support),
            row => row.GetProperty("acceptedReports").GetInt32() == 0,
            "the count to start again");
        Assert.Equal(JsonValueKind.Null, count.GetProperty("blockedAt").ValueKind);
        await EventuallyAsync(
            () => GetAsync(Posts, $"/posts?authorId={target.Id}"),
            posts => posts.GetArrayLength() == 1,
            "the user's posts to come back");

        var resolved = await GetAsync(Reports, $"/reports?reportedUserId={target.Id}&status=Resolved", support);
        Assert.Equal(5, resolved.GetArrayLength());

        // A reporter from before can report again, about another post, and it counts from one.
        var anotherPost = await PostAsync(await SignInAsync(target.Username, "e2e-password-123"), "Click here", "Free money, click here");
        var again = await DecidedReportAsync(reporters[0], target.Id, anotherPost);
        Assert.Equal("Accepted", Status(again));
        Assert.Equal(1, (await GetAsync(Reports, $"/reported-users/{target.Id}", support)).GetProperty("acceptedReports").GetInt32());
    }

    [E2EFact]
    public async Task A_block_that_users_service_refuses_is_compensated()
    {
        // Reports can't block a support account: users-service answers UserBlockFailed, and
        // reports-service takes its block request back (spec/features/04-blocking.md §3).
        var support = await SupportAsync();
        var (_, _, _, reports) = await ReportedByAsync(5, target: support);

        var last = await EventuallyAsync(
            () => GetAsync(Reports, $"/reports/{reports[4].GetProperty("id").GetGuid()}", support),
            report => SagaState(report) == "Failed",
            "the saga to fail");
        Assert.Equal("Accepted", Status(last)); // the report was valid; it stays

        var row = await GetAsync(Reports, $"/reported-users/{support.Id}", support);
        Assert.Equal("protected-account", row.GetProperty("blockFailure").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("blockRequestedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("blockedAt").ValueKind);
        Assert.Equal("Active", (await GetAsync(Users, $"/users/{support.Id}", support)).GetProperty("status").GetString());
    }

    [E2EFact]
    public async Task A_report_on_a_reply_is_checked_and_counted_like_a_report_on_a_post()
    {
        // spec/features/02-posts.md §5, D-24: the reply's id goes in postId; the saga validates it
        // with posts-service, moderation assesses its text, and the accepted report counts.
        var support = await SupportAsync();
        var (target, _, _, reports) = await ReportedByAsync(4);
        Assert.All(reports, report => Assert.Equal("Accepted", Status(report)));
        var thread = await PostAsync(await RegisterAsync("author"), HarmlessTitle, HarmlessContent);
        var reply = await ReplyAsync(target, thread, SpamContent);

        var fifth = await DecidedReportAsync(await RegisterAsync("reporter"), target.Id, reply, "Spam in a reply");
        Assert.Equal("Accepted", Status(fifth));
        var verdict = await GetAsync(Moderation, $"/assessments/{fifth.GetProperty("id").GetGuid()}", support);
        Assert.True(verdict.GetProperty("isViolation").GetBoolean());

        await EventuallyAsync(
            () => GetAsync(Users, $"/users/{target.Id}", support),
            user => user.GetProperty("status").GetString() == "Blocked",
            "the account to be blocked by the report on the reply");

        // The blocked author's reply leaves the thread; their post leaves the list.
        await EventuallyAsync(
            () => GetAsync(Posts, $"/posts/{thread}/replies"),
            replies => replies.GetArrayLength() == 0,
            "the blocked author's reply to leave the thread");
        Assert.Empty((await GetAsync(Posts, $"/posts?authorId={target.Id}")).EnumerateArray());
        Assert.True((await GetAsync(Posts, $"/replies/{reply}")).GetProperty("authorBlocked").GetBoolean());
        Assert.Equal(0, (await GetAsync(Posts, $"/posts/{thread}")).GetProperty("replyCount").GetInt32());
    }
}
