using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Testing;
using Microsoft.EntityFrameworkCore;
using Posts.Infrastructure;

namespace Posts.Tests;

[CollectionDefinition(Name)]
public sealed class PostsCollection : ICollectionFixture<PostsApp>
{
    public const string Name = "posts-service";
}

/// <summary>
/// posts-service on a real PostgreSQL, shared by the test classes. Every test uses fresh author and
/// report ids, so the tests don't see each other's rows. The service applies its own migrations
/// when it starts. The test plays users-service and reports-service by delivering their messages.
/// </summary>
public sealed class PostsApp : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();

    public ServiceFactory<Program, PostsDbContext> Service { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        Service = new ServiceFactory<Program, PostsDbContext>(_postgres.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        await Service.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public Task<HttpResponseMessage> CreateAsync(Guid author, string? title = "A title", string? content = "Some content", string username = "user") =>
        Service.ClientFor(author, username).PostAsJsonAsync("/posts", new { title, content });

    /// <summary>Creates a post and returns it; fails the test when the service refuses it.</summary>
    public async Task<JsonElement> CreatedAsync(Guid author, string title = "A title", string content = "Some content", string username = "user")
    {
        var response = await CreateAsync(author, title, content, username);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<Guid> CreatedIdAsync(Guid author, string title = "A title", string content = "Some content") =>
        (await CreatedAsync(author, title, content)).GetProperty("id").GetGuid();

    public Task<HttpResponseMessage> EditAsync(HttpClient client, Guid post, string? title = "A new title", string? content = "New content") =>
        client.PutAsJsonAsync($"/posts/{post}", new { title, content });

    /// <summary>The post as anyone can read it; fails the test when it isn't there.</summary>
    public async Task<JsonElement> PostAsync(Guid post) =>
        await Service.Anonymous().GetFromJsonAsync<JsonElement>($"/posts/{post}");

    public async Task<HttpStatusCode> StatusOfAsync(Guid post) => (await Service.Anonymous().GetAsync($"/posts/{post}")).StatusCode;

    /// <summary>The ids in <c>GET /posts</c>, in the order the service returns them.</summary>
    public async Task<List<Guid>> ListedIdsAsync(Guid? author = null) =>
        (await ListAsync(author)).Select(post => post.GetProperty("id").GetGuid()).ToList();

    public async Task<List<JsonElement>> ListAsync(Guid? author = null) =>
        (await Service.Anonymous().GetFromJsonAsync<JsonElement>(author is null ? "/posts" : $"/posts?authorId={author}")).EnumerateArray().ToList();

    public Task<HttpResponseMessage> ReplyAsync(Guid author, Guid post, string? content = "A reply", string username = "user") =>
        Service.ClientFor(author, username).PostAsJsonAsync($"/posts/{post}/replies", new { content });

    /// <summary>Adds a reply and returns it; fails the test when the service refuses it.</summary>
    public async Task<JsonElement> RepliedAsync(Guid author, Guid post, string content = "A reply", string username = "user")
    {
        var response = await ReplyAsync(author, post, content, username);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<Guid> RepliedIdAsync(Guid author, Guid post, string content = "A reply") =>
        (await RepliedAsync(author, post, content)).GetProperty("id").GetGuid();

    /// <summary>The ids in <c>GET /posts/{id}/replies</c>, in the order the service returns them.</summary>
    public async Task<List<Guid>> ReplyIdsAsync(Guid post) =>
        (await Service.Anonymous().GetFromJsonAsync<JsonElement>($"/posts/{post}/replies")).EnumerateArray()
        .Select(reply => reply.GetProperty("id").GetGuid()).ToList();

    public async Task<HttpStatusCode> ReplyStatusAsync(Guid reply) => (await Service.Anonymous().GetAsync($"/replies/{reply}")).StatusCode;

    /// <summary>users-service says the account is blocked.</summary>
    public Task<bool> BlockAsync(Guid user, Guid? messageId = null) =>
        Service.DeliverAsync(new UserBlocked(user, "5 accepted reports", DateTimeOffset.UtcNow), messageId);

    /// <summary>users-service says support lifted the block.</summary>
    public Task<bool> UnblockAsync(Guid user, Guid? messageId = null) =>
        Service.DeliverAsync(new UserUnblocked(user, DateTimeOffset.UtcNow), messageId, correlationId: user);

    /// <summary>The replies to ValidatePost that the service has sent for one report.</summary>
    public async Task<IReadOnlyList<PostValidated>> ValidatedAsync(Guid report) =>
        (await Service.OutboxAsync<PostValidated>()).Where(reply => reply.ReportId == report).ToList();

    public async Task<IReadOnlyList<PostValidationFailed>> ValidationFailedAsync(Guid report) =>
        (await Service.OutboxAsync<PostValidationFailed>()).Where(reply => reply.ReportId == report).ToList();

    /// <summary>The envelope's correlation id of every message the service has sent about one report.</summary>
    public async Task<IReadOnlyList<Guid>> CorrelationIdsAsync(Guid report)
    {
        var sent = await Service.QueryAsync(db => db.Set<OutboxMessage>().AsNoTracking().OrderBy(row => row.Seq).ToListAsync());
        return sent
            .Where(row => JsonDocument.Parse(row.Payload).RootElement.TryGetProperty("reportId", out var id) && id.GetString() == report.ToString())
            .Select(row => row.CorrelationId)
            .ToList();
    }

    /// <summary>How many messages the service has sent, of any type.</summary>
    public Task<int> OutboxCountAsync() => Service.QueryAsync(db => db.Set<OutboxMessage>().CountAsync());

    public static async Task<string> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
}
