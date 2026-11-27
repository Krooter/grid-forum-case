using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.Testing;
using Moderation.Domain;
using Moderation.Infrastructure;

namespace Moderation.Tests;

[CollectionDefinition(Name)]
public sealed class ModerationCollection : ICollectionFixture<ModerationApp>
{
    public const string Name = "moderation-service";
}

/// <summary>
/// moderation-service on a real PostgreSQL, shared by the test classes, with the keyword assessor:
/// no test reaches the Claude API. Every test uses fresh report ids, rule codes and keywords, and
/// none changes a seeded rule, so the tests don't see each other's rows. The test plays
/// reports-service by delivering <see cref="AssessReport"/>.
/// </summary>
public sealed class ModerationApp : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();

    public ServiceFactory<Program, ModerationDbContext> Service { get; private set; } = null!;

    public string ConnectionString => _postgres.ConnectionString;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        Service = new ServiceFactory<Program, ModerationDbContext>(_postgres.ConnectionString, ("Moderation:Assessor", "keywords"));
    }

    public async Task DisposeAsync()
    {
        await Service.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <summary>Delivers the saga's command for a new report and returns the report id.</summary>
    public async Task<Guid> AssessAsync(string title, string content, string reason = "This post breaks the rules")
    {
        var reportId = Guid.NewGuid();
        await Service.DeliverAsync(new AssessReport(reportId, Guid.NewGuid(), title, content, reason), correlationId: reportId);
        return reportId;
    }

    /// <summary>The replies the service has sent about one report.</summary>
    public async Task<IReadOnlyList<ReportAssessed>> RepliesAsync(Guid reportId) =>
        (await Service.OutboxAsync<ReportAssessed>()).Where(reply => reply.ReportId == reportId).ToList();

    /// <summary>The stored assessment as support sees it; <c>null</c> when the report has none.</summary>
    public async Task<JsonElement?> AssessmentAsync(Guid reportId)
    {
        var response = await Service.SupportClient().GetAsync($"/assessments/{reportId}");
        return response.StatusCode == HttpStatusCode.NotFound ? null : await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<List<JsonElement>> RulesAsync() =>
        (await Service.Anonymous().GetFromJsonAsync<JsonElement>("/rules")).EnumerateArray().ToList();

    /// <summary>The rule as <c>GET /rules</c> lists it; <c>null</c> when there is no rule with this code.</summary>
    public async Task<JsonElement?> RuleAsync(string code)
    {
        var rule = (await RulesAsync()).SingleOrDefault(rule => rule.GetProperty("code").GetString() == code);
        return rule.ValueKind == JsonValueKind.Undefined ? null : rule;
    }

    /// <summary>Adds a rule as support; fails the test when the service refuses it.</summary>
    public async Task<string> RuleAddedAsync(string keyword, bool active = true, string? code = null)
    {
        code ??= NewCode();
        var response = await Service.SupportClient().PostAsJsonAsync(
            "/rules", new { code, title = "A test rule", description = "Made for one test.", keywords = new[] { keyword }, active });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return code;
    }

    /// <summary>A code no other test uses. "T-" sorts after the seeded "R1" to "R4".</summary>
    public static string NewCode() => $"T-{Guid.NewGuid():N}";

    /// <summary>A keyword no other test's post contains.</summary>
    public static string NewKeyword() => $"kw{Guid.NewGuid():N}";

    public static async Task<string> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
}

/// <summary>The four rules of spec/features/05-moderation.md §1, as the first migration seeds them.</summary>
public static class SeededRules
{
    /// <summary>A rule for a test. A rule is made by the domain, which refuses one that isn't valid.</summary>
    public static Rule Rule(string code, string title, string description, string[] keywords, bool active = true) =>
        Domain.Rule.Create(code, title, description, keywords, active, new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc))
        ?? throw new ArgumentException($"{code} isn't a valid rule.");

    public static readonly Rule Harassment = Rule(
        "R1-harassment",
        "No harassment or hate speech",
        "Insults, personal attacks or hateful language aimed at a person or a group. Criticising an idea or a piece of work is allowed.",
        ["idiot", "moron", "loser", "shut up", "i hate you"]);

    public static readonly Rule Spam = Rule(
        "R2-spam",
        "No spam or advertising",
        "Unsolicited promotion, scams, or the same message posted repeatedly.",
        ["buy now", "free money", "click here", "limited offer", "promo code"]);

    public static readonly Rule PersonalData = Rule(
        "R3-personal-data",
        "No personal data of other people",
        "Someone else's address, phone number, documents or other private details, posted without their consent.",
        ["home address", "phone number is", "passport number"]);

    public static readonly Rule Threats = Rule(
        "R4-threats",
        "No threats or calls for violence",
        "Threatening a person or a group, or encouraging others to harm them.",
        ["kill you", "i will hurt", "i'll find you", "burn down"]);

    public static readonly IReadOnlyList<Rule> All = [Harassment, Spam, PersonalData, Threats];

    // The two posts of 05 §4.
    public const string SpamPost = "Buy now!!! Free money, click here: example.test/win";
    public const string CleanPost = "I think the second movement is played too fast in this recording.";
}
