using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Posts.Tests;

/// <summary>posts-service's own list of blocked accounts: spec/features/02-posts.md §4.</summary>
[Collection(PostsCollection.Name)]
public class BlockedAuthorsTests(PostsApp app)
{
    private readonly Guid _author = Guid.NewGuid();

    // ── what a blocked account can't do ──────────────────────────────────────

    [Fact]
    public async Task A_blocked_account_cannot_create_edit_or_delete_a_post()
    {
        var post = await app.CreatedIdAsync(_author, "Old title", "Old content");
        var client = app.Service.ClientFor(_author); // a token from before the block
        await app.BlockAsync(_author);

        var create = await app.CreateAsync(_author);
        var edit = await app.EditAsync(client, post);
        var delete = await client.DeleteAsync($"/posts/{post}");

        foreach (var response in new[] { create, edit, delete })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("account-blocked", await PostsApp.ErrorCodeAsync(response));
        }
        Assert.Equal("Old title", (await app.PostAsync(post)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_blocked_account_is_refused_as_blocked_also_on_someone_elses_post()
    {
        var blocked = Guid.NewGuid();
        var post = await app.CreatedIdAsync(_author);
        await app.BlockAsync(blocked);
        var client = app.Service.ClientFor(blocked);

        Assert.Equal("account-blocked", await PostsApp.ErrorCodeAsync(await app.EditAsync(client, post)));
        Assert.Equal("account-blocked", await PostsApp.ErrorCodeAsync(await client.DeleteAsync($"/posts/{post}")));
    }

    [Fact]
    public async Task After_the_block_is_lifted_the_account_can_write_again()
    {
        var post = await app.CreatedIdAsync(_author);
        var client = app.Service.ClientFor(_author);
        await app.BlockAsync(_author);

        await app.UnblockAsync(_author);

        Assert.Equal(HttpStatusCode.Created, (await app.CreateAsync(_author)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.EditAsync(client, post)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/posts/{post}")).StatusCode);
    }

    [Fact]
    public async Task A_blocked_account_can_still_read()
    {
        var post = await app.CreatedIdAsync(Guid.NewGuid());
        await app.BlockAsync(_author);
        var client = app.Service.ClientFor(_author);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/posts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/posts/{post}")).StatusCode);
    }

    // ── what happens to a blocked author's posts ─────────────────────────────

    [Fact]
    public async Task The_posts_of_a_blocked_author_leave_the_list_and_come_back_when_the_block_is_lifted()
    {
        var other = Guid.NewGuid();
        var first = await app.CreatedIdAsync(_author, "first");
        var others = await app.CreatedIdAsync(other, "someone else's");
        var second = await app.CreatedIdAsync(_author, "second");

        await app.BlockAsync(_author);

        var everyone = await app.ListedIdsAsync();
        Assert.DoesNotContain(first, everyone);
        Assert.DoesNotContain(second, everyone);
        Assert.Contains(others, everyone);
        Assert.Empty(await app.ListedIdsAsync(_author));
        Assert.Equal([others], await app.ListedIdsAsync(other));

        await app.UnblockAsync(_author);

        Assert.Equal([second, others, first], (await app.ListedIdsAsync()).Where(id => id == first || id == second || id == others));
        Assert.Equal([second, first], await app.ListedIdsAsync(_author));
    }

    [Fact]
    public async Task Posts_of_blocked_authors_do_not_take_places_among_the_newest_100()
    {
        // 100 older posts by an author who stays, then 100 newer ones by an author who gets blocked.
        // Leaving the blocked posts out after taking the newest 100 would give an empty list.
        var staying = Guid.NewGuid();
        var olderPosts = new List<Guid>();
        for (var i = 0; i < 100; i++) olderPosts.Add(await app.CreatedIdAsync(staying, $"post {i}"));
        for (var i = 0; i < 100; i++) await app.CreatedIdAsync(_author, $"post {i}");

        await app.BlockAsync(_author);

        Assert.Equal(olderPosts.AsEnumerable().Reverse(), await app.ListedIdsAsync());
    }

    [Fact]
    public async Task A_blocked_authors_post_is_still_readable_by_id_with_authorBlocked_true()
    {
        var post = await app.CreatedIdAsync(_author, "Great deal", "Buy now!");
        var someoneElses = await app.CreatedIdAsync(Guid.NewGuid());

        await app.BlockAsync(_author);

        var read = await app.Service.SupportClient().GetAsync($"/posts/{post}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var stored = await app.PostAsync(post);
        Assert.True(stored.GetProperty("authorBlocked").GetBoolean());
        Assert.Equal("Great deal", stored.GetProperty("title").GetString());
        Assert.Equal("Buy now!", stored.GetProperty("content").GetString());
        Assert.False((await app.PostAsync(someoneElses)).GetProperty("authorBlocked").GetBoolean());

        await app.UnblockAsync(_author);

        Assert.False((await app.PostAsync(post)).GetProperty("authorBlocked").GetBoolean());
    }

    [Fact]
    public async Task Support_can_delete_a_blocked_authors_post()
    {
        var post = await app.CreatedIdAsync(_author);
        await app.BlockAsync(_author);

        var response = await app.Service.SupportClient().DeleteAsync($"/posts/{post}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await app.StatusOfAsync(post));
    }

    // ── the events, repeated and out of step ─────────────────────────────────

    [Fact]
    public async Task UserBlocked_delivered_twice_is_handled_once()
    {
        var post = await app.CreatedIdAsync(_author);
        var messageId = Guid.NewGuid();

        var first = await app.BlockAsync(_author, messageId);
        var redelivery = await app.BlockAsync(_author, messageId);

        Assert.True(first);
        Assert.False(redelivery); // the inbox dropped it
        Assert.True(await IsBlockedAsync(post));
    }

    [Fact]
    public async Task A_second_UserBlocked_for_a_blocked_account_changes_nothing_and_one_UserUnblocked_lifts_the_block()
    {
        // users-service publishes UserBlocked again when the account was blocked already (01 §5):
        // a new message id, so the inbox lets it through and the handler has to cope.
        var post = await app.CreatedIdAsync(_author);
        await app.BlockAsync(_author);

        Assert.True(await app.BlockAsync(_author));
        Assert.True(await IsBlockedAsync(post));

        await app.UnblockAsync(_author);

        Assert.False(await IsBlockedAsync(post));
        Assert.Equal([post], await app.ListedIdsAsync(_author));
    }

    [Fact]
    public async Task UserUnblocked_delivered_twice_or_for_an_account_that_is_not_blocked_changes_nothing()
    {
        var post = await app.CreatedIdAsync(_author);
        var messageId = Guid.NewGuid();

        Assert.True(await app.UnblockAsync(_author)); // never blocked
        Assert.False(await IsBlockedAsync(post));

        await app.BlockAsync(_author);
        Assert.True(await app.UnblockAsync(_author, messageId));
        Assert.False(await app.UnblockAsync(_author, messageId)); // the inbox dropped it
        Assert.True(await app.UnblockAsync(_author)); // a second copy with a new id

        Assert.False(await IsBlockedAsync(post));
        Assert.Equal(HttpStatusCode.Created, (await app.CreateAsync(_author)).StatusCode);
    }

    [Fact]
    public async Task A_redelivered_UserBlocked_does_not_block_again_after_the_block_was_lifted()
    {
        var post = await app.CreatedIdAsync(_author);
        var blockMessage = Guid.NewGuid();
        await app.BlockAsync(_author, blockMessage);
        await app.UnblockAsync(_author);

        var redelivery = await app.BlockAsync(_author, blockMessage);

        Assert.False(redelivery);
        Assert.False(await IsBlockedAsync(post));
    }

    [Theory]
    [InlineData("block A, block B, unblock A")]
    [InlineData("block B, block A, unblock A")]
    [InlineData("block A, unblock A, block B")]
    public async Task Events_about_different_accounts_do_not_depend_on_the_order_they_arrive_in(string events)
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var (postOfA, postOfB) = (await app.CreatedIdAsync(a), await app.CreatedIdAsync(b));

        foreach (var @event in events.Split(", "))
        {
            var account = @event.EndsWith('A') ? a : b;
            if (@event.StartsWith("block")) await app.BlockAsync(account);
            else await app.UnblockAsync(account);
        }

        Assert.False(await IsBlockedAsync(postOfA));
        Assert.True(await IsBlockedAsync(postOfB));
        Assert.Equal(HttpStatusCode.Created, (await app.CreateAsync(a)).StatusCode);
        Assert.Equal("account-blocked", await PostsApp.ErrorCodeAsync(await app.CreateAsync(b)));
    }

    [Fact]
    public async Task Many_UserBlocked_events_for_one_account_at_the_same_moment_block_it_once()
    {
        // Twenty copies with different message ids race past the inbox. The primary key of
        // blocked_authors makes them one row, so a single UserUnblocked lifts the block.
        var post = await app.CreatedIdAsync(_author);

        var handled = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => app.BlockAsync(_author)));

        Assert.All(handled, Assert.True);
        Assert.True(await IsBlockedAsync(post));

        await app.UnblockAsync(_author);

        Assert.False(await IsBlockedAsync(post));
    }

    [Fact]
    public async Task A_UserBlocked_that_finds_the_account_blocked_is_still_recorded_as_handled()
    {
        // The row is inserted and the primary key refuses the second one (C-05). The refusal must
        // not take the handler's transaction with it: the inbox row of every copy is committed,
        // so a redelivery of any of them is dropped.
        var post = await app.CreatedIdAsync(_author);
        var messageIds = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();

        var handled = await Task.WhenAll(messageIds.Select(id => app.BlockAsync(_author, id)));
        await app.UnblockAsync(_author);
        var redelivered = new List<bool>();
        foreach (var id in messageIds) redelivered.Add(await app.BlockAsync(_author, id));

        Assert.All(handled, Assert.True);
        Assert.All(redelivered, Assert.False);
        Assert.False(await IsBlockedAsync(post));
    }

    [Fact]
    public async Task The_block_events_send_nothing()
    {
        var before = await app.OutboxCountAsync();

        await app.BlockAsync(_author);
        await app.UnblockAsync(_author);

        Assert.Equal(before, await app.OutboxCountAsync());
    }

    // ── replies (02 §4) ──────────────────────────────────────────────────────

    [Fact]
    public async Task A_blocked_account_cannot_reply_edit_or_delete_a_reply()
    {
        var post = await app.CreatedIdAsync(Guid.NewGuid());
        var reply = await app.RepliedIdAsync(_author, post);
        await app.BlockAsync(_author);
        var client = app.Service.ClientFor(_author);

        foreach (var response in new[]
                 {
                     await app.ReplyAsync(_author, post),
                     await client.PutAsJsonAsync($"/replies/{reply}", new { content = "changed" }),
                     await client.DeleteAsync($"/replies/{reply}"),
                 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("account-blocked", await PostsApp.ErrorCodeAsync(response));
        }
    }

    [Fact]
    public async Task A_blocked_authors_replies_leave_the_thread_and_its_count_and_come_back_when_the_block_is_lifted()
    {
        var post = await app.CreatedIdAsync(Guid.NewGuid());
        var other = await app.RepliedIdAsync(Guid.NewGuid(), post);
        var theirs = await app.RepliedIdAsync(_author, post);

        await app.BlockAsync(_author);
        Assert.Equal([other], await app.ReplyIdsAsync(post));
        Assert.Equal(1, (await app.PostAsync(post)).GetProperty("replyCount").GetInt32());

        await app.UnblockAsync(_author);
        Assert.Equal([other, theirs], await app.ReplyIdsAsync(post));
        Assert.Equal(2, (await app.PostAsync(post)).GetProperty("replyCount").GetInt32());
    }

    [Fact]
    public async Task A_blocked_authors_reply_is_still_readable_by_id_with_authorBlocked_true()
    {
        var reply = await app.RepliedIdAsync(_author, await app.CreatedIdAsync(Guid.NewGuid()));

        await app.BlockAsync(_author);

        var read = await app.Service.Anonymous().GetFromJsonAsync<JsonElement>($"/replies/{reply}");
        Assert.True(read.GetProperty("authorBlocked").GetBoolean());
    }

    private async Task<bool> IsBlockedAsync(Guid postOfTheAccount) =>
        (await app.PostAsync(postOfTheAccount)).GetProperty("authorBlocked").GetBoolean();
}
