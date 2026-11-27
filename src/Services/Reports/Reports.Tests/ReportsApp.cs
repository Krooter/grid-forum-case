using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.Testing;
using Reports.Infrastructure;

namespace Reports.Tests;

[CollectionDefinition(Name)]
public sealed class ReportsCollection : ICollectionFixture<ReportsApp>
{
    public const string Name = "reports-service";
}

/// <summary>
/// reports-service on a real PostgreSQL, shared by the test classes. Every test uses fresh user and
/// post ids, so the tests don't see each other's rows. The test plays posts-service,
/// moderation-service and users-service by delivering their replies.
/// </summary>
public sealed class ReportsApp : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();

    public ServiceFactory<Program, ReportsDbContext> Service { get; private set; } = null!;

    public string ConnectionString => _postgres.ConnectionString;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        Service = new ServiceFactory<Program, ReportsDbContext>(_postgres.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        await Service.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public Task<HttpResponseMessage> FileAsync(Guid reporter, Guid reportedUser, Guid? post = null, string reason = "This post breaks the rules") =>
        Service.ClientFor(reporter).PostAsJsonAsync("/reports", new { reportedUserId = reportedUser, postId = post ?? Guid.NewGuid(), reason });

    /// <summary>Files a report and returns its id; fails the test when the service refuses it.</summary>
    public async Task<Guid> FiledAsync(Guid reporter, Guid reportedUser, Guid? post = null)
    {
        var response = await FileAsync(reporter, reportedUser, post);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>posts-service's and moderation-service's replies for a report whose post breaks a rule.</summary>
    public async Task AcceptAsync(Guid reportId)
    {
        await Service.DeliverAsync(new PostValidated(reportId, Guid.NewGuid(), "Title", "Buy now! Free money"));
        await Service.DeliverAsync(new ReportAssessed(reportId, true, "R2-spam", "Advertising", "keywords"));
    }

    public async Task<Guid> AcceptedAsync(Guid reporter, Guid reportedUser)
    {
        var reportId = await FiledAsync(reporter, reportedUser);
        await AcceptAsync(reportId);
        return reportId;
    }

    /// <summary>The report as support sees it, with its saga.</summary>
    public async Task<JsonElement> ReportAsync(Guid reportId) =>
        await Service.SupportClient().GetFromJsonAsync<JsonElement>($"/reports/{reportId}");

    public async Task<string> StatusAsync(Guid reportId) => (await ReportAsync(reportId)).GetProperty("status").GetString()!;

    public async Task<string> SagaStateAsync(Guid reportId) =>
        (await ReportAsync(reportId)).GetProperty("saga").GetProperty("state").GetString()!;

    /// <summary>The reported user's row; <c>null</c> when nobody has reported them.</summary>
    public async Task<JsonElement?> ReportedUserAsync(Guid userId)
    {
        var response = await Service.SupportClient().GetAsync($"/reported-users/{userId}");
        return response.StatusCode == HttpStatusCode.NotFound ? null : await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<int> AcceptedReportsAsync(Guid userId) =>
        (await ReportedUserAsync(userId))?.GetProperty("acceptedReports").GetInt32() ?? 0;

    /// <summary>The BlockUser commands the service has sent for one user.</summary>
    public async Task<IReadOnlyList<BlockUser>> BlockCommandsAsync(Guid userId) =>
        (await Service.OutboxAsync<BlockUser>()).Where(command => command.UserId == userId).ToList();

    public static async Task<string> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
}
