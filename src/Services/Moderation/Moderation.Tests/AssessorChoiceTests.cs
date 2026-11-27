using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Forum.Contracts;
using Forum.EventBus.RabbitMq;
using Forum.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moderation.Application;
using Moderation.Infrastructure;
using Moderation.Infrastructure.Assessors;

namespace Moderation.Tests;

/// <summary>Which assessor <c>Moderation:Assessor</c> selects: the table of spec/features/05-moderation.md §2.</summary>
public class AssessorChoiceRuleTests
{
    [Theory]
    [InlineData("auto", "a-key", "claude")]
    [InlineData("auto", null, "keywords")]
    [InlineData("auto", "", "keywords")]
    [InlineData("auto", "   ", "keywords")]
    [InlineData("claude", "a-key", "claude")]
    [InlineData("claude", null, "claude")]
    [InlineData("keywords", "a-key", "keywords")]
    [InlineData("keywords", null, "keywords")]
    public void The_setting_and_the_api_key_decide_the_assessor(string setting, string? apiKey, string expected)
    {
        Assert.Equal(expected, AssessorChoice.Resolve(setting, apiKey));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_setting_that_is_missing_means_auto(string? setting)
    {
        Assert.Equal("claude", AssessorChoice.Resolve(setting, "a-key"));
        Assert.Equal("keywords", AssessorChoice.Resolve(setting, null));
    }

    [Theory]
    [InlineData("Claude", "claude")]
    [InlineData(" KEYWORDS ", "keywords")]
    public void The_setting_is_read_without_regard_to_case_or_spaces(string setting, string expected)
    {
        Assert.Equal(expected, AssessorChoice.Resolve(setting, null));
    }

    [Fact]
    public void Any_other_setting_is_an_error()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessorChoice.Resolve("gpt", "a-key"));

        Assert.Contains("Moderation:Assessor", error.Message);
        Assert.DoesNotContain("a-key", error.Message);
    }

    [Fact]
    public void The_default_setting_is_auto_and_the_default_model_is_the_small_one()
    {
        var options = new ModerationOptions();

        Assert.Equal("auto", options.Assessor);
        Assert.Equal("claude-haiku-5-5", options.Model);
    }
}

/// <summary>The same choice in the running service, and the Claude assessor inside the <c>AssessReport</c> handler.</summary>
[Collection(ModerationCollection.Name)]
public class AssessorChoiceTests(ModerationApp app)
{
    private ServiceFactory<Program, ModerationDbContext> ServiceWith(string? assessor, string apiKey)
    {
        // An empty key is how Compose passes "no key"; it also hides a real key on the machine that runs the tests.
        var settings = new List<(string, string)> { ("ANTHROPIC_API_KEY", apiKey) };
        if (assessor is not null) settings.Add(("Moderation:Assessor", assessor));
        return new ServiceFactory<Program, ModerationDbContext>(app.ConnectionString, [.. settings]);
    }

    private static Type AssessorOf(WebApplicationFactory<Program> service)
    {
        using var scope = service.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IAssessor>().GetType();
    }

    [Theory]
    [InlineData("keywords", "", typeof(KeywordAssessor))]
    [InlineData("keywords", FakeClaude.ApiKey, typeof(KeywordAssessor))]
    [InlineData("claude", FakeClaude.ApiKey, typeof(ClaudeAssessor))]
    [InlineData("claude", "", typeof(ClaudeAssessor))]
    [InlineData("auto", FakeClaude.ApiKey, typeof(ClaudeAssessor))]
    [InlineData("auto", "", typeof(KeywordAssessor))]
    [InlineData(null, FakeClaude.ApiKey, typeof(ClaudeAssessor))] // auto is the default
    [InlineData(null, "", typeof(KeywordAssessor))]
    public async Task The_service_uses_the_assessor_its_configuration_selects(string? assessor, string apiKey, Type expected)
    {
        await using var service = ServiceWith(assessor, apiKey);

        Assert.Equal(expected, AssessorOf(service));
    }

    [Fact]
    public async Task The_service_does_not_start_with_an_assessor_it_does_not_know()
    {
        await using var service = ServiceWith("gpt", "");

        Assert.Throws<InvalidOperationException>(() => service.Services);
    }

    // ── Claude inside the handler ────────────────────────────────────────────

    private WebApplicationFactory<Program> ServiceWithClaude(FakeClaude claude) =>
        ServiceWith("claude", FakeClaude.ApiKey).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient(ClaudeAssessor.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => claude)));

    private static Task DeliverAsync(WebApplicationFactory<Program> service, AssessReport command) =>
        service.Services.GetRequiredService<IMessageDispatcher>().DispatchAsync(new MessageEnvelope(
            Guid.NewGuid(), nameof(AssessReport), command.ReportId, DateTimeOffset.UtcNow, MessageJson.Serialize(command)));

    [Fact]
    public async Task With_Claude_the_reply_and_the_stored_assessment_carry_Claudes_verdict()
    {
        var claude = FakeClaude.Answering(new { isViolation = true, ruleCode = "R1-harassment", rationale = "A personal attack on another member." });
        await using var service = ServiceWithClaude(claude);
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Opinion", "People like you should stay away from music.", "insulting");

        await DeliverAsync(service, command);

        var expected = new ReportAssessed(command.ReportId, true, "R1-harassment", "A personal attack on another member.", "claude");
        Assert.Equal(expected, Assert.Single(await app.RepliesAsync(command.ReportId)));
        var stored = (await app.AssessmentAsync(command.ReportId))!.Value;
        Assert.Equal("claude", stored.GetProperty("assessor").GetString());
        Assert.Equal("R1-harassment", stored.GetProperty("ruleCode").GetString());

        // The request went out with the active rules of the database and the post of the command.
        var text = Assert.Single(claude.Calls).UserText;
        Assert.All(SeededRules.All, rule => Assert.Contains(rule.Code, text));
        Assert.Contains("People like you should stay away from music.", text);
        Assert.Contains("insulting", text);
    }

    [Fact]
    public async Task With_Claude_a_second_copy_of_the_command_does_not_call_Claude_again()
    {
        var claude = FakeClaude.Answering(new { isViolation = false, ruleCode = (string?)null, rationale = "Nothing wrong." });
        await using var service = ServiceWithClaude(claude);
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Tempo", SeededRules.CleanPost, "spam");

        await DeliverAsync(service, command);
        await DeliverAsync(service, command);

        Assert.Single(claude.Calls);
        Assert.Single(await app.RepliesAsync(command.ReportId));
    }

    [Fact]
    public async Task When_Claude_fails_the_report_is_assessed_by_the_keywords_and_the_reply_says_so()
    {
        var claude = FakeClaude.Failing(HttpStatusCode.InternalServerError);
        await using var service = ServiceWithClaude(claude);
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam");

        await DeliverAsync(service, command);

        Assert.Single(claude.Calls);
        var reply = Assert.Single(await app.RepliesAsync(command.ReportId));
        Assert.True(reply.IsViolation);
        Assert.Equal("R2-spam", reply.RuleCode);
        Assert.Equal("keywords", reply.Assessor);
        Assert.Equal("keywords", (await app.AssessmentAsync(command.ReportId))!.Value.GetProperty("assessor").GetString());
    }

    [Fact]
    public async Task When_Claude_names_a_rule_that_support_has_deactivated_the_keywords_decide()
    {
        var keyword = ModerationApp.NewKeyword();
        var code = await app.RuleAddedAsync(keyword, active: false);
        var claude = FakeClaude.Answering(new { isViolation = true, ruleCode = code, rationale = "Breaks the test rule." });
        await using var service = ServiceWithClaude(claude);
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Title", $"A post with {keyword} in it.", "reason");

        await DeliverAsync(service, command);

        // The inactive rule wasn't sent, and an answer that names it isn't taken.
        Assert.DoesNotContain(code, Assert.Single(claude.Calls).UserText);
        Assert.Equal(
            new ReportAssessed(command.ReportId, false, null, "The post contains no keyword of an active rule.", "keywords"),
            Assert.Single(await app.RepliesAsync(command.ReportId)));
    }

    [Fact]
    public async Task No_response_of_the_service_carries_the_api_key()
    {
        await using var service = ServiceWithClaude(FakeClaude.Failing(HttpStatusCode.Unauthorized));
        var command = new AssessReport(Guid.NewGuid(), Guid.NewGuid(), "Great deal", SeededRules.SpamPost, "spam");
        await DeliverAsync(service, command);

        using var client = service.CreateClient();
        var health = await client.GetStringAsync("/health");
        var rules = await client.GetStringAsync("/rules");
        var assessment = (await app.AssessmentAsync(command.ReportId))!.Value.GetRawText();
        var reply = JsonSerializer.Serialize(Assert.Single(await app.RepliesAsync(command.ReportId)));

        Assert.All(new[] { health, rules, assessment, reply }, body => Assert.DoesNotContain(FakeClaude.ApiKey, body));
    }
}
