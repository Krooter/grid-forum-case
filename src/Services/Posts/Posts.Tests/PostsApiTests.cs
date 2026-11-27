using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Posts.Tests;

/// <summary>The posts and their API: spec/features/02-posts.md §1 and §3.</summary>
[Collection(PostsCollection.Name)]
public class PostsApiTests(PostsApp app)
{
    private readonly Guid _author = Guid.NewGuid();

    // ── POST /posts ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Creating_a_post_stores_it_with_the_author_from_the_token()
    {
        var response = await app.CreateAsync(_author, "Tempo in the Adagio", "Too fast for my taste", username: "clara");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var post = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = post.GetProperty("id").GetGuid();
        Assert.Equal($"/posts/{id}", response.Headers.Location?.ToString());
        Assert.Equal(_author, post.GetProperty("authorId").GetGuid());
        Assert.Equal("clara", post.GetProperty("authorName").GetString());
        Assert.Equal("Tempo in the Adagio", post.GetProperty("title").GetString());
        Assert.Equal("Too fast for my taste", post.GetProperty("content").GetString());
        Assert.Equal(post.GetProperty("createdAt").GetDateTimeOffset(), post.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.False(post.GetProperty("authorBlocked").GetBoolean());

        Assert.Equal(post.GetRawText(), (await app.PostAsync(id)).GetRawText());
    }

    [Fact]
    public async Task A_post_in_a_response_has_exactly_the_fields_of_the_spec()
    {
        var post = await app.CreatedAsync(_author);

        Assert.Equal(
            ["id", "authorId", "authorName", "title", "content", "createdAt", "updatedAt", "lastActivityAt", "replyCount", "authorBlocked"],
            post.EnumerateObject().Select(field => field.Name));
    }

    [Fact]
    public async Task An_author_named_in_the_request_body_is_ignored()
    {
        var someoneElse = Guid.NewGuid();

        var response = await app.Service.ClientFor(_author, "clara").PostAsJsonAsync(
            "/posts", new { title = "t", content = "c", authorId = someoneElse, authorName = "robert" });

        var post = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(_author, post.GetProperty("authorId").GetGuid());
        Assert.Equal("clara", post.GetProperty("authorName").GetString());
        Assert.Empty(await app.ListAsync(someoneElse));
    }

    [Fact]
    public async Task Writing_needs_a_logged_in_user()
    {
        var post = await app.CreatedIdAsync(_author);
        var anonymous = app.Service.Anonymous();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/posts", new { title = "t", content = "c" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.EditAsync(anonymous, post)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/posts/{post}")).StatusCode);
        Assert.Equal("A title", (await app.PostAsync(post)).GetProperty("title").GetString());
    }

    public static TheoryData<string?, string?> InvalidPosts => new()
    {
        { "", "content" },
        { "   ", "content" },
        { null, "content" },
        { new string('t', 201), "content" },
        { "title", "" },
        { "title", " \n " },
        { "title", null },
        { "title", new string('c', 5001) },
    };

    [Theory]
    [MemberData(nameof(InvalidPosts))]
    public async Task A_post_with_an_empty_or_too_long_title_or_content_is_refused(string? title, string? content)
    {
        var response = await app.CreateAsync(_author, title, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-post", await PostsApp.ErrorCodeAsync(response));
        Assert.Empty(await app.ListAsync(_author));
    }

    [Fact]
    public async Task A_post_with_text_the_database_cannot_store_is_refused_as_invalid()
    {
        // A NUL character can't go into a PostgreSQL text column; found in review, it used to be a 500.
        var inTitle = await app.CreateAsync(_author, "A title\0", "Some content");
        var inContent = await app.CreateAsync(_author, "A title", "Some\0content");

        Assert.Equal("invalid-post", await PostsApp.ErrorCodeAsync(inTitle));
        Assert.Equal("invalid-post", await PostsApp.ErrorCodeAsync(inContent));
    }

    [Fact]
    public async Task A_title_of_200_and_a_content_of_5000_characters_are_accepted()
    {
        // Counted as characters, not as UTF-16 units: the last one of each is outside the BMP.
        var title = new string('t', 199) + "𝄞";
        var content = new string('c', 4999) + "𝄞";

        var post = await app.CreatedAsync(_author, title, content);

        Assert.Equal(title, post.GetProperty("title").GetString());
        Assert.Equal(content, post.GetProperty("content").GetString());
    }

    // ── GET /posts and GET /posts/{id} ───────────────────────────────────────

    [Fact]
    public async Task Anyone_can_read_the_list_and_a_post()
    {
        var post = await app.CreatedIdAsync(_author);
        var anonymous = app.Service.Anonymous();

        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/posts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/posts/{post}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Service.ClientFor(Guid.NewGuid()).GetAsync($"/posts/{post}")).StatusCode);
    }

    [Fact]
    public async Task Without_replies_the_list_is_newest_first()
    {
        var first = await app.CreatedIdAsync(_author, "first");
        var second = await app.CreatedIdAsync(_author, "second");
        var third = await app.CreatedIdAsync(Guid.NewGuid(), "third");

        Assert.Equal([second, first], await app.ListedIdsAsync(_author));

        var everyone = await app.ListedIdsAsync();
        Assert.Equal([third, second, first], everyone.Where(id => id == first || id == second || id == third));
        var activity = (await app.ListAsync()).Select(post => post.GetProperty("lastActivityAt").GetDateTimeOffset()).ToList();
        Assert.Equal(activity.OrderByDescending(at => at), activity);
    }

    [Fact]
    public async Task The_list_can_be_narrowed_to_one_author()
    {
        var other = Guid.NewGuid();
        var mine = await app.CreatedIdAsync(_author);
        var theirs = await app.CreatedIdAsync(other);

        Assert.Equal([mine], await app.ListedIdsAsync(_author));
        Assert.Equal([theirs], await app.ListedIdsAsync(other));
        Assert.Empty(await app.ListedIdsAsync(Guid.NewGuid()));

        var everyone = await app.ListedIdsAsync();
        Assert.Contains(mine, everyone);
        Assert.Contains(theirs, everyone);
    }

    [Fact]
    public async Task The_list_stops_at_the_100_with_the_latest_activity()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 103; i++) ids.Add(await app.CreatedIdAsync(_author, $"post {i}"));
        var newest100 = ids.AsEnumerable().Reverse().Take(100).ToList();

        Assert.Equal(newest100, await app.ListedIdsAsync(_author));
        Assert.Equal(newest100, await app.ListedIdsAsync());
    }

    [Fact]
    public async Task A_post_that_does_not_exist_is_not_found()
    {
        var missing = Guid.NewGuid();
        var client = app.Service.ClientFor(_author);

        var read = await client.GetAsync($"/posts/{missing}");
        var edit = await app.EditAsync(client, missing);
        var delete = await client.DeleteAsync($"/posts/{missing}");
        var deleteBySupport = await app.Service.SupportClient().DeleteAsync($"/posts/{missing}");

        foreach (var response in new[] { read, edit, delete, deleteBySupport })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("post-not-found", await PostsApp.ErrorCodeAsync(response));
        }
    }

    // ── PUT /posts/{id} ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_author_can_replace_the_title_and_the_content()
    {
        var created = await app.CreatedAsync(_author, "Old title", "Old content", username: "clara");
        var id = created.GetProperty("id").GetGuid();

        var response = await app.EditAsync(app.Service.ClientFor(_author, "clara"), id, "New title", "New content");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, edited.GetProperty("id").GetGuid());
        Assert.Equal("New title", edited.GetProperty("title").GetString());
        Assert.Equal("New content", edited.GetProperty("content").GetString());
        Assert.Equal(_author, edited.GetProperty("authorId").GetGuid());
        Assert.Equal("clara", edited.GetProperty("authorName").GetString());
        Assert.Equal(created.GetProperty("createdAt").GetDateTimeOffset(), edited.GetProperty("createdAt").GetDateTimeOffset());
        Assert.True(edited.GetProperty("updatedAt").GetDateTimeOffset() > edited.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(edited.GetRawText(), (await app.PostAsync(id)).GetRawText());
    }

    [Theory]
    [MemberData(nameof(InvalidPosts))]
    public async Task An_edit_with_an_empty_or_too_long_title_or_content_is_refused(string? title, string? content)
    {
        var post = await app.CreatedIdAsync(_author, "Old title", "Old content");

        var response = await app.EditAsync(app.Service.ClientFor(_author), post, title, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-post", await PostsApp.ErrorCodeAsync(response));
        var stored = await app.PostAsync(post);
        Assert.Equal("Old title", stored.GetProperty("title").GetString());
        Assert.Equal("Old content", stored.GetProperty("content").GetString());
    }

    [Fact]
    public async Task Nobody_but_the_author_can_edit_a_post_not_even_support()
    {
        var post = await app.CreatedIdAsync(_author, "Old title", "Old content");

        var bySomeoneElse = await app.EditAsync(app.Service.ClientFor(Guid.NewGuid()), post);
        var bySupport = await app.EditAsync(app.Service.SupportClient(), post);

        foreach (var response in new[] { bySomeoneElse, bySupport })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("not-allowed", await PostsApp.ErrorCodeAsync(response));
        }
        Assert.Equal("Old title", (await app.PostAsync(post)).GetProperty("title").GetString());
    }

    // ── DELETE /posts/{id} ───────────────────────────────────────────────────

    [Fact]
    public async Task The_author_can_delete_a_post()
    {
        var post = await app.CreatedIdAsync(_author);

        var response = await app.Service.ClientFor(_author).DeleteAsync($"/posts/{post}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await app.StatusOfAsync(post));
        Assert.Empty(await app.ListAsync(_author));
    }

    [Fact]
    public async Task Support_can_delete_anyones_post()
    {
        var post = await app.CreatedIdAsync(_author);

        var response = await app.Service.SupportClient().DeleteAsync($"/posts/{post}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await app.StatusOfAsync(post));
    }

    [Fact]
    public async Task Someone_else_cannot_delete_a_post()
    {
        var post = await app.CreatedIdAsync(_author);

        var response = await app.Service.ClientFor(Guid.NewGuid()).DeleteAsync($"/posts/{post}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("not-allowed", await PostsApp.ErrorCodeAsync(response));
        Assert.Equal(HttpStatusCode.OK, await app.StatusOfAsync(post));
    }

    [Fact]
    public async Task Of_many_deletes_of_one_post_at_the_same_moment_exactly_one_deletes_it()
    {
        var post = await app.CreatedIdAsync(_author);
        var client = app.Service.ClientFor(_author);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.DeleteAsync($"/posts/{post}")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task The_service_reports_its_health()
    {
        var health = await app.Service.Anonymous().GetFromJsonAsync<JsonElement>("/health");

        Assert.Equal("posts-service", health.GetProperty("service").GetString());
        Assert.Equal("ok", health.GetProperty("status").GetString());
    }
}
