using Moderation.Application;
using Moderation.Domain;

namespace Moderation.Tests;

/// <summary>The keyword assessor of spec/features/05-moderation.md §2, as a pure function: no database, no network.</summary>
public class KeywordAssessorTests
{
    public static TheoryData<string, string> SeededKeywords()
    {
        var data = new TheoryData<string, string>();
        foreach (var rule in SeededRules.All)
            foreach (var keyword in rule.Keywords)
                data.Add(rule.Code, keyword);
        return data;
    }

    [Theory]
    [MemberData(nameof(SeededKeywords))]
    public void A_post_that_contains_a_keyword_of_a_seeded_rule_breaks_that_rule(string ruleCode, string keyword)
    {
        var verdict = KeywordAssessor.Assess(SeededRules.All, "A thread", $"Well, {keyword} and that is all.");

        Assert.True(verdict.IsViolation);
        Assert.Equal(ruleCode, verdict.RuleCode);
        Assert.Equal("keywords", verdict.Assessor);
    }

    [Fact]
    public void A_post_without_any_keyword_is_not_a_violation()
    {
        var verdict = KeywordAssessor.Assess(SeededRules.All, "Tempo", "Too fast for my taste, but beautifully phrased.");

        Assert.False(verdict.IsViolation);
        Assert.Null(verdict.RuleCode);
        Assert.Equal("keywords", verdict.Assessor);
        Assert.NotEmpty(verdict.Rationale);
    }

    [Theory]
    [InlineData("BUY NOW while it lasts")]
    [InlineData("Buy Now while it lasts")]
    [InlineData("you can bUy nOw")]
    public void Matching_ignores_case(string content)
    {
        var verdict = KeywordAssessor.Assess(SeededRules.All, "Offer", content);

        Assert.True(verdict.IsViolation);
        Assert.Equal("R2-spam", verdict.RuleCode);
    }

    [Fact]
    public void A_keyword_written_in_capitals_in_the_rule_matches_a_post_in_lower_case()
    {
        var rule = SeededRules.Rule("X1", "Shouting", "Writing in capitals.", ["FORBIDDEN"]);

        Assert.True(KeywordAssessor.Assess([rule], "t", "this is forbidden here").IsViolation);
    }

    [Fact]
    public void The_keyword_can_be_in_the_title_or_in_the_content()
    {
        Assert.Equal("R2-spam", KeywordAssessor.Assess(SeededRules.All, "Promo code inside", "Nothing to see.").RuleCode);
        Assert.Equal("R2-spam", KeywordAssessor.Assess(SeededRules.All, "Nothing to see", "Use my promo code.").RuleCode);
    }

    [Fact]
    public void The_rationale_names_the_keyword()
    {
        var verdict = KeywordAssessor.Assess(SeededRules.All, "Hello", "I know your home address.");

        Assert.Equal("R3-personal-data", verdict.RuleCode);
        Assert.Contains("\"home address\"", verdict.Rationale);
    }

    [Fact]
    public void An_inactive_rule_is_not_used()
    {
        var inactiveSpam = SeededRules.Rule("R2-spam", "No spam", "Advertising.", ["buy now"], active: false);

        var verdict = KeywordAssessor.Assess([SeededRules.Harassment, inactiveSpam], "Offer", "Buy now!");

        Assert.False(verdict.IsViolation);
        Assert.Null(verdict.RuleCode);
    }

    [Fact]
    public void An_inactive_rule_does_not_hide_an_active_one_that_also_matches()
    {
        var inactiveHarassment = SeededRules.Rule("R1-harassment", "No harassment", "Insults.", ["idiot"], active: false);

        var verdict = KeywordAssessor.Assess([inactiveHarassment, SeededRules.Spam], "Offer", "Buy now, idiot!");

        Assert.Equal("R2-spam", verdict.RuleCode);
    }

    [Fact]
    public void When_several_rules_match_the_first_by_code_is_reported_whatever_order_they_come_in()
    {
        const string content = "Buy now, you idiot, or I will hurt you.";

        var inOrder = KeywordAssessor.Assess(SeededRules.All, "t", content);
        var reversed = KeywordAssessor.Assess(SeededRules.All.Reverse(), "t", content);

        Assert.Equal("R1-harassment", inOrder.RuleCode);
        Assert.Equal("R1-harassment", reversed.RuleCode);
    }

    [Fact]
    public void Without_rules_nothing_is_a_violation()
    {
        Assert.False(KeywordAssessor.Assess([], "Offer", SeededRules.SpamPost).IsViolation);
    }

    [Fact]
    public async Task The_reporters_reason_is_not_searched_for_keywords()
    {
        var post = new ReportedPost("Tempo", SeededRules.CleanPost, "Spam! Buy now, free money, click here, idiot");

        var verdict = await new KeywordAssessor().AssessAsync(SeededRules.All, post, CancellationToken.None);

        Assert.False(verdict.IsViolation);
    }

    // ── 05 §4 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_spam_post_of_the_spec_is_a_violation_of_R2_spam()
    {
        var verdict = await new KeywordAssessor().AssessAsync(
            SeededRules.All, new ReportedPost("Great deal", SeededRules.SpamPost, "spam"), CancellationToken.None);

        Assert.Equal(new Verdict(true, "R2-spam", verdict.Rationale, "keywords"), verdict);
        Assert.Contains("\"buy now\"", verdict.Rationale);
    }

    [Fact]
    public async Task The_post_about_the_tempo_is_not_a_violation_whatever_the_reason_says()
    {
        var verdict = await new KeywordAssessor().AssessAsync(
            SeededRules.All, new ReportedPost("Second movement", SeededRules.CleanPost, "I don't like this user"), CancellationToken.None);

        Assert.False(verdict.IsViolation);
        Assert.Null(verdict.RuleCode);
    }
}
