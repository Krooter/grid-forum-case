using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;

namespace Users.Tests;

/// <summary>
/// Blocking through the BlockUser command and unblocking by support: spec/features/01-accounts.md §5,
/// and what reports-service expects in return (spec/features/04-blocking.md §2 to §4).
/// </summary>
[Collection(UsersCollection.Name)]
public class BlockingTests(UsersApp app)
{
    private static Task<HttpResponseMessage> UnblockAsync(HttpClient client, Guid id) => client.PostAsync($"/users/{id}/unblock", null);

    // ── BlockUser: the four rows of 01 §5 ────────────────────────────────────

    [Fact]
    public async Task Blocking_an_active_user_sets_the_status_reason_and_time_and_publishes_UserBlocked()
    {
        var account = await app.RegisteredAsync();
        var report = Guid.NewGuid();
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        var handled = await app.BlockAsync(account.Id, "5 accepted reports", report);

        Assert.True(handled);
        var stored = await app.AccountAsync(account.Id);
        Assert.Equal("Blocked", stored.GetProperty("status").GetString());
        Assert.Equal("5 accepted reports", stored.GetProperty("blockedReason").GetString());
        var blockedAt = stored.GetProperty("blockedAt").GetDateTimeOffset();
        Assert.InRange(blockedAt, before, DateTimeOffset.UtcNow.AddSeconds(5));

        var published = Assert.Single(await app.BlockedEventsAsync(account.Id));
        Assert.Equal(new UserBlocked(account.Id, "5 accepted reports", blockedAt), published);
        Assert.Equal([report], await app.CorrelationIdsAsync<UserBlocked>(account.Id)); // the reply belongs to the report
        Assert.Empty(await app.BlockFailuresAsync(account.Id));
    }

    [Fact]
    public async Task Blocking_a_blocked_account_changes_nothing_and_publishes_UserBlocked_again_with_the_stored_reason_and_time()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id, "5 accepted reports");
        var blocked = (await app.AccountAsync(account.Id)).GetRawText();

        var handled = await app.BlockAsync(account.Id, "6 accepted reports");

        Assert.True(handled); // a new message, not a redelivery
        Assert.Equal(blocked, (await app.AccountAsync(account.Id)).GetRawText());
        var published = await app.BlockedEventsAsync(account.Id);
        Assert.Equal(2, published.Count);
        Assert.Equal("5 accepted reports", published[1].Reason);
        Assert.Equal(published[0], published[1]);
    }

    [Fact]
    public async Task Blocking_an_account_that_does_not_exist_answers_UserBlockFailed_user_not_found()
    {
        var (nobody, report) = (Guid.NewGuid(), Guid.NewGuid());

        var handled = await app.BlockAsync(nobody, reportId: report);

        Assert.True(handled);
        Assert.Equal(new UserBlockFailed(nobody, report, "user-not-found"), Assert.Single(await app.BlockFailuresAsync(nobody)));
        Assert.Equal([report], await app.CorrelationIdsAsync<UserBlockFailed>(nobody));
        Assert.Empty(await app.BlockedEventsAsync(nobody));
        Assert.Empty(await app.StoredAccountsAsync(account => account.Id == nobody));
    }

    [Fact]
    public async Task Blocking_a_support_account_answers_UserBlockFailed_protected_account_and_leaves_it_active()
    {
        var support = await app.SeededSupportIdAsync();
        var report = Guid.NewGuid();

        var handled = await app.BlockAsync(support, reportId: report);

        Assert.True(handled);
        Assert.Contains(new UserBlockFailed(support, report, "protected-account"), await app.BlockFailuresAsync(support));
        Assert.Empty(await app.BlockedEventsAsync(support));
        Assert.Equal("Active", await app.StatusAsync(support));
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(UsersApp.SupportUsername, UsersApp.SupportPassword)).StatusCode);
    }

    // ── BlockUser delivered twice ────────────────────────────────────────────

    [Fact]
    public async Task A_BlockUser_delivered_twice_is_handled_once()
    {
        var account = await app.RegisteredAsync();
        var (report, messageId) = (Guid.NewGuid(), Guid.NewGuid());

        var first = await app.BlockAsync(account.Id, "5 accepted reports", report, messageId);
        var blocked = (await app.AccountAsync(account.Id)).GetRawText();
        var redelivery = await app.BlockAsync(account.Id, "5 accepted reports", report, messageId);

        Assert.True(first);
        Assert.False(redelivery); // the inbox dropped it
        Assert.Single(await app.BlockedEventsAsync(account.Id));
        Assert.Equal(blocked, (await app.AccountAsync(account.Id)).GetRawText());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_BlockUser_that_fails_delivered_twice_answers_once(bool supportAccount)
    {
        var target = supportAccount ? await app.SeededSupportIdAsync() : Guid.NewGuid();
        var (report, messageId) = (Guid.NewGuid(), Guid.NewGuid());

        var first = await app.BlockAsync(target, reportId: report, messageId: messageId);
        var redelivery = await app.BlockAsync(target, reportId: report, messageId: messageId);

        Assert.True(first);
        Assert.False(redelivery);
        Assert.Single(await app.BlockFailuresAsync(target), failure => failure.ReportId == report);
    }

    [Fact]
    public async Task A_second_copy_of_a_failed_BlockUser_under_a_new_message_id_gives_the_same_answer()
    {
        var (nobody, report) = (Guid.NewGuid(), Guid.NewGuid());

        await app.BlockAsync(nobody, reportId: report);
        await app.BlockAsync(nobody, reportId: report);

        var failures = await app.BlockFailuresAsync(nobody);
        Assert.Equal(2, failures.Count);
        Assert.All(failures, failure => Assert.Equal(new UserBlockFailed(nobody, report, "user-not-found"), failure));
    }

    [Fact]
    public async Task Two_BlockUser_commands_at_the_same_moment_block_the_account_once()
    {
        var account = await app.RegisteredAsync();

        // Without the row lock both would find the account active and each would write its own
        // reason and time; with it, the second finds the first one's block (C-05).
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => app.BlockAsync(account.Id, $"reason {i}")));

        var published = await app.BlockedEventsAsync(account.Id);
        Assert.Equal(8, published.Count);
        Assert.Single(published.Distinct());
        var stored = await app.AccountAsync(account.Id);
        Assert.Equal(published[0].Reason, stored.GetProperty("blockedReason").GetString());
        Assert.Equal(published[0].BlockedAt, stored.GetProperty("blockedAt").GetDateTimeOffset());
    }

    // ── unblocking ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Support_lifts_a_block_and_UserUnblocked_is_published()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);
        var support = await app.SignedInAsync(UsersApp.SupportUsername, UsersApp.SupportPassword);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        var response = await UnblockAsync(support, account.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answered = await UsersApp.JsonAsync(response);
        UsersApp.AssertAccountShape(answered);
        Assert.Equal(account.Id, answered.GetProperty("id").GetGuid());
        foreach (var seen in new[] { answered, await app.AccountAsync(account.Id) })
        {
            Assert.Equal("Active", seen.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, seen.GetProperty("blockedReason").ValueKind);
            Assert.Equal(JsonValueKind.Null, seen.GetProperty("blockedAt").ValueKind);
        }

        var published = Assert.Single(await app.UnblockedEventsAsync(account.Id));
        Assert.InRange(published.UnblockedAt, before, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Equal([account.Id], await app.CorrelationIdsAsync<UserUnblocked>(account.Id)); // 11 §1: the user
    }

    [Fact]
    public async Task An_unblocked_account_can_sign_in_again_at_once_and_write_again()
    {
        var account = await app.RegisteredAsync();
        var oldToken = await app.SignedInAsync(account);
        await app.BlockAsync(account.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.LoginAsync(account.Username, account.Password)).StatusCode);

        await UnblockAsync(app.Service.SupportClient(), account.Id);

        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(account.Username, account.Password)).StatusCode);
        var rename = await oldToken.PutAsync($"/users/{account.Id}", JsonContent.Create(new { displayName = "Back again" }));
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
    }

    [Fact]
    public async Task Unblocking_an_active_account_is_refused_and_publishes_nothing()
    {
        var account = await app.RegisteredAsync();

        var response = await UnblockAsync(app.Service.SupportClient(), account.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("not-blocked", await UsersApp.ErrorCodeAsync(response));
        Assert.Empty(await app.UnblockedEventsAsync(account.Id));
    }

    [Fact]
    public async Task Unblocking_twice_lifts_the_block_once()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);
        var support = app.Service.SupportClient();

        var first = await UnblockAsync(support, account.Id);
        var second = await UnblockAsync(support, account.Id);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("not-blocked", await UsersApp.ErrorCodeAsync(second));
        Assert.Single(await app.UnblockedEventsAsync(account.Id));
    }

    [Fact]
    public async Task Of_many_unblocks_at_the_same_moment_one_lifts_the_block_and_publishes()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id);
        var support = app.Service.SupportClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => UnblockAsync(support, account.Id)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await app.UnblockedEventsAsync(account.Id));
    }

    [Fact]
    public async Task Unblocking_an_account_that_does_not_exist_is_not_found()
    {
        var response = await UnblockAsync(app.Service.SupportClient(), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("user-not-found", await UsersApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Only_support_can_unblock()
    {
        var account = await app.RegisteredAsync();
        var someoneElse = await app.RegisteredAsync();
        var oldToken = await app.SignedInAsync(account);
        await app.BlockAsync(account.Id);

        var byAnotherUser = await UnblockAsync(app.ClientFor(someoneElse), account.Id);
        var byTheAccountItself = await UnblockAsync(oldToken, account.Id);

        Assert.Equal(HttpStatusCode.Forbidden, byAnotherUser.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byTheAccountItself.StatusCode);
        Assert.Equal("Blocked", await app.StatusAsync(account.Id));
        Assert.Empty(await app.UnblockedEventsAsync(account.Id));
    }

    [Fact]
    public async Task An_unblocked_account_can_be_blocked_again_with_a_new_reason_and_time()
    {
        var account = await app.RegisteredAsync();
        await app.BlockAsync(account.Id, "first block");
        await UnblockAsync(app.Service.SupportClient(), account.Id);

        await app.BlockAsync(account.Id, "second block");

        var stored = await app.AccountAsync(account.Id);
        Assert.Equal("Blocked", stored.GetProperty("status").GetString());
        Assert.Equal("second block", stored.GetProperty("blockedReason").GetString());
        var published = await app.BlockedEventsAsync(account.Id);
        Assert.Equal(["first block", "second block"], published.Select(e => e.Reason));
        Assert.True(published[1].BlockedAt > published[0].BlockedAt);
        Assert.Equal(published[1].BlockedAt, stored.GetProperty("blockedAt").GetDateTimeOffset());
    }
}
