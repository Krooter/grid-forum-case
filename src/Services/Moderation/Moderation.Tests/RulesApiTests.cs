using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Moderation.Tests;

/// <summary>The forum rules and their API: spec/features/05-moderation.md §1.</summary>
[Collection(ModerationCollection.Name)]
public class RulesApiTests(ModerationApp app)
{
    private readonly string _code = ModerationApp.NewCode();
    private readonly string _keyword = ModerationApp.NewKeyword();

    private object NewRule(string? code = null, bool active = true) => new
    {
        code = code ?? _code,
        title = "No off-topic posts",
        description = "Posts that have nothing to do with the forum's subject.",
        keywords = new[] { _keyword, "second keyword" },
        active,
    };

    private static string[] Keywords(JsonElement rule) =>
        rule.GetProperty("keywords").EnumerateArray().Select(keyword => keyword.GetString()!).ToArray();

    // ── GET /rules ───────────────────────────────────────────────────────────

    [Fact]
    public async Task A_new_database_starts_with_the_four_rules_of_the_spec()
    {
        foreach (var expected in SeededRules.All)
        {
            var rule = (await app.RuleAsync(expected.Code))!.Value;

            Assert.Equal(expected.Title, rule.GetProperty("title").GetString());
            Assert.Equal(expected.Description, rule.GetProperty("description").GetString());
            Assert.Equal(expected.Keywords, Keywords(rule));
            Assert.True(rule.GetProperty("active").GetBoolean());
        }
    }

    [Fact]
    public async Task Anyone_can_read_the_rules_and_they_come_ordered_by_code()
    {
        await app.RuleAddedAsync(_keyword, code: $"A-{Guid.NewGuid():N}");
        await app.RuleAddedAsync(_keyword, code: $"z-{Guid.NewGuid():N}");

        var response = await app.Service.Anonymous().GetAsync("/rules");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var codes = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Select(rule => rule.GetProperty("code").GetString()!).ToList();
        Assert.Equal(codes.Order(StringComparer.Ordinal), codes);
        Assert.Equal(
            ["R1-harassment", "R2-spam", "R3-personal-data", "R4-threats"],
            codes.Where(code => code.StartsWith('R')));
    }

    // ── POST /rules ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Support_can_add_a_rule()
    {
        var response = await app.Service.SupportClient().PostAsJsonAsync("/rules", NewRule(active: false));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/rules/{_code}", response.Headers.Location?.ToString());
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var listed = (await app.RuleAsync(_code))!.Value;
        foreach (var rule in new[] { created, listed })
        {
            Assert.Equal(_code, rule.GetProperty("code").GetString());
            Assert.Equal("No off-topic posts", rule.GetProperty("title").GetString());
            Assert.Equal("Posts that have nothing to do with the forum's subject.", rule.GetProperty("description").GetString());
            Assert.Equal([_keyword, "second keyword"], Keywords(rule));
            Assert.False(rule.GetProperty("active").GetBoolean());
        }
    }

    [Fact]
    public async Task A_rule_added_without_keywords_or_an_active_flag_is_active_and_has_no_keywords()
    {
        var response = await app.Service.SupportClient().PostAsJsonAsync(
            "/rules", new { code = _code, title = "No duplicates", description = "The same thread opened twice." });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rule = (await app.RuleAsync(_code))!.Value;
        Assert.True(rule.GetProperty("active").GetBoolean());
        Assert.Empty(Keywords(rule));
    }

    [Fact]
    public async Task Only_support_can_add_a_rule()
    {
        var byUser = await app.Service.ClientFor(Guid.NewGuid()).PostAsJsonAsync("/rules", NewRule());
        var byNobody = await app.Service.Anonymous().PostAsJsonAsync("/rules", NewRule());

        Assert.Equal(HttpStatusCode.Forbidden, byUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, byNobody.StatusCode);
        Assert.Null(await app.RuleAsync(_code));
    }

    public static TheoryData<string, object> InvalidRules() => new()
    {
        { "no code", new { title = "t", description = "d", keywords = new[] { "k" }, active = true } },
        { "an empty code", new { code = "", title = "t", description = "d" } },
        { "a code with a space", new { code = "R9 bad", title = "t", description = "d" } },
        { "a code with a slash", new { code = "R9/bad", title = "t", description = "d" } },
        { "a code of 65 characters", new { code = new string('c', 65), title = "t", description = "d" } },
        { "no title", new { code = "R9-invalid", description = "d" } },
        { "a blank title", new { code = "R9-invalid", title = "   ", description = "d" } },
        { "a title of 201 characters", new { code = "R9-invalid", title = new string('t', 201), description = "d" } },
        { "no description", new { code = "R9-invalid", title = "t" } },
        { "a blank description", new { code = "R9-invalid", title = "t", description = " " } },
        { "a blank keyword", new { code = "R9-invalid", title = "t", description = "d", keywords = new[] { "ok", "  " } } },
        { "a keyword that is null", new { code = "R9-invalid", title = "t", description = "d", keywords = new string?[] { null } } },
        { "a keyword of 101 characters", new { code = "R9-invalid", title = "t", description = "d", keywords = new[] { new string('k', 101) } } },
    };

    [Theory]
    [MemberData(nameof(InvalidRules))]
    public async Task A_rule_that_is_not_valid_is_refused(string what, object rule)
    {
        var response = await app.Service.SupportClient().PostAsJsonAsync("/rules", rule);

        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"A rule with {what} got {response.StatusCode}");
        Assert.Equal("invalid-rule", await ModerationApp.ErrorCodeAsync(response));
        Assert.Null(await app.RuleAsync("R9-invalid"));
    }

    [Fact]
    public async Task A_second_rule_with_the_same_code_is_refused_and_the_first_stays_as_it_was()
    {
        await app.RuleAddedAsync(_keyword, code: _code);

        var second = await app.Service.SupportClient().PostAsJsonAsync(
            "/rules", new { code = _code, title = "Another title", description = "Another description", keywords = new[] { "other" } });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("rule-code-taken", await ModerationApp.ErrorCodeAsync(second));
        var rule = (await app.RuleAsync(_code))!.Value;
        Assert.Equal("A test rule", rule.GetProperty("title").GetString());
        Assert.Equal([_keyword], Keywords(rule));
    }

    [Fact]
    public async Task A_seeded_code_is_taken()
    {
        var response = await app.Service.SupportClient().PostAsJsonAsync("/rules", NewRule(code: "R2-spam"));

        Assert.Equal("rule-code-taken", await ModerationApp.ErrorCodeAsync(response));
        Assert.Equal("No spam or advertising", (await app.RuleAsync("R2-spam"))!.Value.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Of_many_rules_added_with_one_code_at_the_same_moment_exactly_one_gets_in()
    {
        // The primary key decides, not a query before the insert (C-05).
        var support = app.Service.SupportClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => support.PostAsJsonAsync("/rules", NewRule())));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(19, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await app.RulesAsync(), rule => rule.GetProperty("code").GetString() == _code);
    }

    // ── PUT /rules/{code} ────────────────────────────────────────────────────

    [Fact]
    public async Task Support_can_replace_a_rules_title_description_keywords_and_active_flag()
    {
        await app.RuleAddedAsync(_keyword, code: _code);
        var otherKeyword = ModerationApp.NewKeyword();

        var response = await app.Service.SupportClient().PutAsJsonAsync(
            $"/rules/{_code}",
            new { code = "ignored-in-the-body", title = "New title", description = "New description", keywords = new[] { otherKeyword }, active = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replaced = await response.Content.ReadFromJsonAsync<JsonElement>();
        var listed = (await app.RuleAsync(_code))!.Value;
        foreach (var rule in new[] { replaced, listed })
        {
            Assert.Equal(_code, rule.GetProperty("code").GetString());
            Assert.Equal("New title", rule.GetProperty("title").GetString());
            Assert.Equal("New description", rule.GetProperty("description").GetString());
            Assert.Equal([otherKeyword], Keywords(rule));
            Assert.False(rule.GetProperty("active").GetBoolean());
        }
        Assert.Null(await app.RuleAsync("ignored-in-the-body"));
    }

    [Fact]
    public async Task Replacing_a_rule_that_does_not_exist_is_not_found()
    {
        var response = await app.Service.SupportClient().PutAsJsonAsync($"/rules/{_code}", NewRule());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("rule-not-found", await ModerationApp.ErrorCodeAsync(response));
        Assert.Null(await app.RuleAsync(_code));
    }

    [Fact]
    public async Task Replacing_a_rule_with_one_that_is_not_valid_is_refused()
    {
        await app.RuleAddedAsync(_keyword, code: _code);

        var response = await app.Service.SupportClient().PutAsJsonAsync(
            $"/rules/{_code}", new { title = "", description = "d", keywords = new[] { "k" }, active = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid-rule", await ModerationApp.ErrorCodeAsync(response));
        Assert.Equal("A test rule", (await app.RuleAsync(_code))!.Value.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Only_support_can_replace_a_rule()
    {
        await app.RuleAddedAsync(_keyword, code: _code);
        var change = new { title = "Changed", description = "Changed", keywords = Array.Empty<string>(), active = false };

        var byUser = await app.Service.ClientFor(Guid.NewGuid()).PutAsJsonAsync($"/rules/{_code}", change);
        var byNobody = await app.Service.Anonymous().PutAsJsonAsync($"/rules/{_code}", change);

        Assert.Equal(HttpStatusCode.Forbidden, byUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, byNobody.StatusCode);
        var rule = (await app.RuleAsync(_code))!.Value;
        Assert.Equal("A test rule", rule.GetProperty("title").GetString());
        Assert.True(rule.GetProperty("active").GetBoolean());
    }

    // ── DELETE /rules/{code} ─────────────────────────────────────────────────

    [Fact]
    public async Task Support_can_delete_a_rule_and_deleting_it_again_changes_nothing()
    {
        await app.RuleAddedAsync(_keyword, code: _code);

        var first = await app.Service.SupportClient().DeleteAsync($"/rules/{_code}");
        var again = await app.Service.SupportClient().DeleteAsync($"/rules/{_code}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Null(await app.RuleAsync(_code));
        Assert.Equal(4, (await app.RulesAsync()).Count(rule => rule.GetProperty("code").GetString()!.StartsWith('R')));
    }

    [Fact]
    public async Task Only_support_can_delete_a_rule()
    {
        await app.RuleAddedAsync(_keyword, code: _code);

        var byUser = await app.Service.ClientFor(Guid.NewGuid()).DeleteAsync($"/rules/{_code}");
        var byNobody = await app.Service.Anonymous().DeleteAsync($"/rules/{_code}");

        Assert.Equal(HttpStatusCode.Forbidden, byUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, byNobody.StatusCode);
        Assert.NotNull(await app.RuleAsync(_code));
    }

    // ── only active rules are used in an assessment ──────────────────────────

    [Fact]
    public async Task A_rule_is_used_in_an_assessment_only_while_it_is_active()
    {
        await app.RuleAddedAsync(_keyword, active: false, code: _code);
        var content = $"A post that says {_keyword.ToUpperInvariant()} in capitals.";

        var whileInactive = await app.AssessAsync("Title", content);
        await app.Service.SupportClient().PutAsJsonAsync(
            $"/rules/{_code}", new { title = "A test rule", description = "Made for one test.", keywords = new[] { _keyword }, active = true });
        var whileActive = await app.AssessAsync("Title", content);

        Assert.False(Assert.Single(await app.RepliesAsync(whileInactive)).IsViolation);
        var violation = Assert.Single(await app.RepliesAsync(whileActive));
        Assert.True(violation.IsViolation);
        Assert.Equal(_code, violation.RuleCode);
    }

    [Fact]
    public async Task A_deleted_rule_is_not_used_in_an_assessment()
    {
        await app.RuleAddedAsync(_keyword, code: _code);
        await app.Service.SupportClient().DeleteAsync($"/rules/{_code}");

        var report = await app.AssessAsync("Title", $"A post that says {_keyword}.");

        Assert.False(Assert.Single(await app.RepliesAsync(report)).IsViolation);
    }

    [Fact]
    public async Task The_service_says_it_is_healthy()
    {
        var health = await app.Service.Anonymous().GetFromJsonAsync<JsonElement>("/health");

        Assert.Equal("moderation-service", health.GetProperty("service").GetString());
        Assert.Equal("ok", health.GetProperty("status").GetString());
    }
}
