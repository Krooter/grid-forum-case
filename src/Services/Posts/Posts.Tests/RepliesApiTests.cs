using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Posts.Application;

namespace Posts.Tests;

/// <summary>Replies and their API: spec/features/02-posts.md §2 and §3 (D-24).</summary>
[Collection(PostsCollection.Name)]
public class RepliesApiTests(PostsApp app)
{
    private readonly Guid _author = Guid.NewGuid();
    private readonly Guid _replier = Guid.NewGuid();

    // ── POST /posts/{id}/replies ─────────────────────────────────────────────

    [Fact]
    public async Task Replying_stores_the_reply_with_the_author_from_the_token()
    {
        var post = await app.CreatedIdAsync(_author);

        var response = await app.ReplyAsync(_replier, post, "  Agreed, far too fast  ", username: "robert");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var reply = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = reply.GetProperty("id").GetGuid();
        Assert.Equal($"/replies/{id}", response.Headers.Location?.ToString());
        Assert.Equal(post, reply.GetProperty("postId").GetGuid());
        Assert.Equal(_replier, reply.GetProperty("authorId").GetGuid());
        Assert.Equal("robert", reply.GetProperty("authorName").GetString());
        Assert.Equal("Agreed, far too fast", reply.GetProperty("content").GetString());
        Assert.False(reply.GetProperty("authorBlocked").GetBoolean());

        Assert.Equal(reply.GetRawText(), (await app.Service.Anonymous().GetFromJsonAsync<JsonElement>($"/replies/{id}")).GetRawText());
    }

    [Fact]
    public async Task A_reply_in_a_response_has_exactly_the_fields_of_the_spec()
    {
        var reply = await app.RepliedAsync(_replier, await app.CreatedIdAsync(_author));

        Assert.Equal(
            ["id", "postId", "authorId", "authorName", "content", "createdAt", "updatedAt", "authorBlocked"],
            reply.EnumerateObject().Select(field => field.Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_reply_is_refused_as_invalid_reply(string? content)
    {
        var response = await app.ReplyAsync(_replier, await app.CreatedIdAsync(_author), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-reply", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_reply_of_more_than_5000_characters_is_refused_as_invalid_reply()
    {
        var response = await app.ReplyAsync(_replier, await app.CreatedIdAsync(_author), new string('a', 5001));

        Assert.Equal("invalid-reply", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Replying_needs_a_logged_in_user()
    {
        var post = await app.CreatedIdAsync(_author);

        var response = await app.Service.Anonymous().PostAsJsonAsync($"/posts/{post}/replies", new { content = "hi" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_reply_to_a_post_that_does_not_exist_is_refused_by_the_foreign_key_as_post_not_found()
    {
        // ReplyService reads no post before the insert: this 404 can only come from the foreign key.
        var response = await app.ReplyAsync(_replier, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("post-not-found", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_reply_to_a_deleted_post_is_post_not_found()
    {
        var post = await app.CreatedIdAsync(_author);
        await app.Service.ClientFor(_author).DeleteAsync($"/posts/{post}");

        var response = await app.ReplyAsync(_replier, post);

        Assert.Equal("post-not-found", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Replies_and_a_delete_of_their_post_at_the_same_moment_leave_no_reply_without_its_post()
    {
        var post = await app.CreatedIdAsync(_author);

        var replies = Enumerable.Range(0, 8).Select(i => app.ReplyAsync(Guid.NewGuid(), post, $"reply {i}")).ToList();
        var delete = app.Service.ClientFor(_author).DeleteAsync($"/posts/{post}");
        var answers = await Task.WhenAll(replies);
        await delete;

        // Each reply was either written before the delete, and deleted with the post, or refused.
        Assert.All(answers, answer => Assert.Contains(answer.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.NotFound }));
        Assert.Equal(0, await app.Service.QueryAsync(db => Task.FromResult(db.Replies.Count(reply => reply.PostId == post))));
    }

    // ── GET /posts/{id}/replies, GET /replies/{id} ───────────────────────────

    [Fact]
    public async Task A_posts_replies_are_listed_oldest_first()
    {
        var post = await app.CreatedIdAsync(_author);
        var first = await app.RepliedIdAsync(_replier, post, "first");
        var second = await app.RepliedIdAsync(_author, post, "second");
        await app.RepliedIdAsync(_replier, await app.CreatedIdAsync(_author), "elsewhere");

        Assert.Equal([first, second], await app.ReplyIdsAsync(post));
    }

    [Fact]
    public async Task The_replies_of_a_post_that_does_not_exist_are_post_not_found()
    {
        var response = await app.Service.Anonymous().GetAsync($"/posts/{Guid.NewGuid()}/replies");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("post-not-found", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task A_reply_that_does_not_exist_is_reply_not_found()
    {
        var response = await app.Service.Anonymous().GetAsync($"/replies/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("reply-not-found", await PostsApp.ErrorCodeAsync(response));
    }

    // ── PUT /replies/{id} ────────────────────────────────────────────────────

    [Fact]
    public async Task The_author_can_edit_a_reply()
    {
        var reply = await app.RepliedIdAsync(_replier, await app.CreatedIdAsync(_author), "frist");

        var response = await app.Service.ClientFor(_replier).PutAsJsonAsync($"/replies/{reply}", new { content = " first " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("first", edited.GetProperty("content").GetString());
        Assert.True(edited.GetProperty("updatedAt").GetDateTimeOffset() > edited.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Someone_else_and_support_cannot_edit_a_reply()
    {
        var reply = await app.RepliedIdAsync(_replier, await app.CreatedIdAsync(_author));

        foreach (var client in new[] { app.Service.ClientFor(_author), app.Service.SupportClient() })
        {
            var response = await client.PutAsJsonAsync($"/replies/{reply}", new { content = "changed" });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("not-allowed", await PostsApp.ErrorCodeAsync(response));
        }
    }

    [Fact]
    public async Task Editing_checks_the_content_before_the_reply()
    {
        var response = await app.Service.ClientFor(_replier).PutAsJsonAsync($"/replies/{Guid.NewGuid()}", new { content = "" });

        Assert.Equal("invalid-reply", await PostsApp.ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Editing_a_reply_that_does_not_exist_is_reply_not_found()
    {
        var response = await app.Service.ClientFor(_replier).PutAsJsonAsync($"/replies/{Guid.NewGuid()}", new { content = "x" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("reply-not-found", await PostsApp.ErrorCodeAsync(response));
    }

    // ── DELETE /replies/{id}, DELETE /posts/{id} ─────────────────────────────

    [Fact]
    public async Task The_author_or_support_can_delete_a_reply_and_no_one_else()
    {
        var post = await app.CreatedIdAsync(_author);
        var byAuthor = await app.RepliedIdAsync(_replier, post);
        var bySupport = await app.RepliedIdAsync(_replier, post);

        var refused = await app.Service.ClientFor(_author).DeleteAsync($"/replies/{byAuthor}");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("not-allowed", await PostsApp.ErrorCodeAsync(refused));

        Assert.Equal(HttpStatusCode.NoContent, (await app.Service.ClientFor(_replier).DeleteAsync($"/replies/{byAuthor}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.Service.SupportClient().DeleteAsync($"/replies/{bySupport}")).StatusCode);
        Assert.Empty(await app.ReplyIdsAsync(post));

        var again = await app.Service.ClientFor(_replier).DeleteAsync($"/replies/{byAuthor}");
        Assert.Equal("reply-not-found", await PostsApp.ErrorCodeAsync(again));
    }

    [Fact]
    public async Task Deleting_a_post_deletes_its_replies()
    {
        var post = await app.CreatedIdAsync(_author);
        var reply = await app.RepliedIdAsync(_replier, post);

        await app.Service.ClientFor(_author).DeleteAsync($"/posts/{post}");

        Assert.Equal(HttpStatusCode.NotFound, await app.ReplyStatusAsync(reply));
    }

    // ── replyCount and the order of the list ─────────────────────────────────

    [Fact]
    public async Task A_post_counts_its_replies()
    {
        var post = await app.CreatedIdAsync(_author);
        Assert.Equal(0, (await app.PostAsync(post)).GetProperty("replyCount").GetInt32());

        await app.RepliedIdAsync(_replier, post);
        await app.RepliedIdAsync(_author, post);

        Assert.Equal(2, (await app.PostAsync(post)).GetProperty("replyCount").GetInt32());
        Assert.Equal(2, (await app.ListAsync(_author)).Single(p => p.GetProperty("id").GetGuid() == post).GetProperty("replyCount").GetInt32());
    }

    [Fact]
    public async Task A_reply_moves_its_post_to_the_top_of_the_list_and_an_edit_of_the_post_does_not()
    {
        var older = await app.CreatedIdAsync(_author, "older");
        var newer = await app.CreatedIdAsync(_author, "newer");
        Assert.Equal([newer, older], await app.ListedIdsAsync(_author));

        var reply = await app.RepliedAsync(_replier, older);

        Assert.Equal([older, newer], await app.ListedIdsAsync(_author));
        Assert.Equal(reply.GetProperty("createdAt").GetDateTimeOffset(), (await app.PostAsync(older)).GetProperty("lastActivityAt").GetDateTimeOffset());

        await app.EditAsync(app.Service.ClientFor(_author), newer);
        Assert.Equal([older, newer], await app.ListedIdsAsync(_author));
    }

    [Fact]
    public async Task Deleting_a_reply_does_not_move_its_post_back()
    {
        var post = await app.CreatedIdAsync(_author);
        var reply = await app.RepliedAsync(_replier, post);

        await app.Service.ClientFor(_replier).DeleteAsync($"/replies/{reply.GetProperty("id").GetGuid()}");

        Assert.Equal(reply.GetProperty("createdAt").GetDateTimeOffset(), (await app.PostAsync(post)).GetProperty("lastActivityAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task An_earlier_reply_time_written_after_a_later_one_does_not_move_the_post_back()
    {
        // Two replies at the same moment can commit in the other order than their times: the update
        // keeps the later time because its condition holds the comparison (02 §2, C-05).
        var post = await app.CreatedIdAsync(_author);
        var later = await app.RepliedAsync(_replier, post);
        var laterAt = later.GetProperty("createdAt").GetDateTime().ToUniversalTime();

        await using (var scope = app.Service.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IPostRepository>().MoveLastReplyForwardAsync(post, laterAt.AddSeconds(-1), CancellationToken.None);

        Assert.Equal(later.GetProperty("createdAt").GetDateTimeOffset(), (await app.PostAsync(post)).GetProperty("lastActivityAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Many_replies_at_the_same_moment_leave_the_post_at_the_latest_reply()
    {
        var post = await app.CreatedIdAsync(_author);

        var replies = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => app.RepliedAsync(Guid.NewGuid(), post, $"reply {i}")));

        var latest = replies.Max(reply => reply.GetProperty("createdAt").GetDateTimeOffset());
        var read = await app.PostAsync(post);
        Assert.Equal(latest, read.GetProperty("lastActivityAt").GetDateTimeOffset());
        Assert.Equal(8, read.GetProperty("replyCount").GetInt32());
    }
}
