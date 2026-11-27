using Moderation.Domain;

namespace Moderation.Tests;

/// <summary>
/// The domain's rules, with no database and no network: what a valid rule is
/// (spec/features/05-moderation.md §1), a rule's keywords in a post (05 §2) and an assessment (05 §3).
/// </summary>
public class RuleTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

    private static Rule? Create(
        string? code = "R9-test", string? title = "A title", string? description = "A description", string?[]? keywords = null, bool? active = null) =>
        Rule.Create(code, title, description, keywords, active, Now);

    // ── what a valid rule is ─────────────────────────────────────────────────

    [Fact]
    public void A_valid_rule_keeps_what_it_was_given()
    {
        var rule = Create("R9-test", "No off-topic posts", "Posts about something else.", ["off-topic", "unrelated"], active: false)!;

        Assert.Equal("R9-test", rule.Code);
        Assert.Equal("R9-test", rule.Id);
        Assert.Equal("No off-topic posts", rule.Title);
        Assert.Equal("Posts about something else.", rule.Description);
        Assert.Equal(["off-topic", "unrelated"], rule.Keywords);
        Assert.False(rule.Active);
        Assert.Equal(Now, rule.CreatedAt);
        Assert.Equal(Now, rule.UpdatedAt);
    }

    [Fact]
    public void A_rule_has_no_keywords_and_is_active_unless_it_says_otherwise()
    {
        var rule = Create(keywords: null, active: null)!;

        Assert.Empty(rule.Keywords);
        Assert.True(rule.Active);
    }

    [Fact]
    public void The_title_the_description_and_the_keywords_are_trimmed()
    {
        var rule = Create(title: "  A title ", description: "\tA description\n", keywords: [" first ", "second  "])!;

        Assert.Equal("A title", rule.Title);
        Assert.Equal("A description", rule.Description);
        Assert.Equal(["first", "second"], rule.Keywords);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("R1-harassment")]
    [InlineData("A.b_c-9")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123")] // 64 characters
    public void A_code_of_1_to_64_letters_digits_dots_underscores_or_hyphens_is_valid(string code)
    {
        Assert.True(Rule.IsValidCode(code));
        Assert.Equal(code, Create(code)!.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("R9 bad")]
    [InlineData(" R9")]
    [InlineData("R9/bad")]
    [InlineData("R9é")]
    [InlineData("R9\n")] // found in review: "$" in the old pattern let a final line break through
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")] // 65 characters
    public void Any_other_code_is_not_valid(string? code)
    {
        Assert.False(Rule.IsValidCode(code));
        Assert.Null(Create(code));
    }

    [Fact]
    public void A_title_is_1_to_200_characters()
    {
        Assert.NotNull(Create(title: new string('t', Rule.MaxTitleLength)));
        Assert.Null(Create(title: new string('t', Rule.MaxTitleLength + 1)));
        Assert.Null(Create(title: null));
        Assert.Null(Create(title: "   "));
    }

    [Fact]
    public void A_description_is_1_to_2000_characters()
    {
        Assert.NotNull(Create(description: new string('d', Rule.MaxDescriptionLength)));
        Assert.Null(Create(description: new string('d', Rule.MaxDescriptionLength + 1)));
        Assert.Null(Create(description: null));
        Assert.Null(Create(description: " "));
    }

    [Fact]
    public void A_rule_has_at_most_50_keywords()
    {
        string[] Keywords(int count) => Enumerable.Range(0, count).Select(number => $"keyword {number}").ToArray();

        Assert.NotNull(Create(keywords: Keywords(Rule.MaxKeywords)));
        Assert.Null(Create(keywords: Keywords(Rule.MaxKeywords + 1)));
    }

    [Fact]
    public void A_keyword_is_1_to_100_characters()
    {
        Assert.NotNull(Create(keywords: [new string('k', Rule.MaxKeywordLength)]));
        Assert.Null(Create(keywords: [new string('k', Rule.MaxKeywordLength + 1)]));
        Assert.Null(Create(keywords: ["ok", "  "]));
        Assert.Null(Create(keywords: ["ok", null]));
    }

    [Fact]
    public void The_lengths_are_counted_after_trimming()
    {
        Assert.NotNull(Create(
            title: $"  {new string('t', Rule.MaxTitleLength)}  ",
            description: $"  {new string('d', Rule.MaxDescriptionLength)}  ",
            keywords: [$"  {new string('k', Rule.MaxKeywordLength)}  "]));
    }

    [Fact]
    public void Text_the_database_cannot_store_is_not_a_rule()
    {
        Assert.Null(Create(title: "A\0title"));
        Assert.Null(Create(description: "A\0description"));
        Assert.Null(Create(keywords: ["key\0word"]));
    }

    // ── a rule's keywords in a post ──────────────────────────────────────────

    [Fact]
    public void A_rule_finds_its_keyword_in_the_title_or_in_the_content_ignoring_case()
    {
        var rule = Create(keywords: ["Promo Code"])!;

        Assert.Equal("Promo Code", rule.KeywordIn("PROMO CODE inside", "Nothing to see."));
        Assert.Equal("Promo Code", rule.KeywordIn("Nothing to see", "Use my promo code."));
        Assert.Null(rule.KeywordIn("Nothing to see", "Nothing to see either."));
    }

    [Fact]
    public void Of_several_keywords_in_a_post_the_first_of_the_rule_is_the_one_found()
    {
        var rule = Create(keywords: ["absent", "second", "first"])!;

        Assert.Equal("second", rule.KeywordIn("A title", "The first and the second."));
    }

    [Fact]
    public void A_rule_without_keywords_finds_none()
    {
        Assert.Null(Create()!.KeywordIn("Any title", "Any content"));
    }

    // ── an assessment ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, "R2-spam", "claude")]
    [InlineData(false, null, "keywords")]
    public void An_assessment_records_the_verdict_on_a_report(bool isViolation, string? ruleCode, string assessor)
    {
        var (reportId, postId) = (Guid.NewGuid(), Guid.NewGuid());

        var assessment = Assessment.Record(reportId, postId, new Verdict(isViolation, ruleCode, "Because.", assessor), Now);

        Assert.Equal(reportId, assessment.ReportId);
        Assert.Equal(reportId, assessment.Id);
        Assert.Equal(postId, assessment.PostId);
        Assert.Equal(isViolation, assessment.IsViolation);
        Assert.Equal(ruleCode, assessment.RuleCode);
        Assert.Equal("Because.", assessment.Rationale);
        Assert.Equal(assessor, assessment.Assessor);
        Assert.Equal(Now, assessment.AssessedAt);
    }

    [Fact]
    public void An_assessment_by_an_assessor_that_does_not_exist_is_refused()
    {
        var verdict = new Verdict(false, null, "Because.", "someone-else");

        Assert.Throws<ArgumentException>(() => Assessment.Record(Guid.NewGuid(), Guid.NewGuid(), verdict, Now));
    }
}
