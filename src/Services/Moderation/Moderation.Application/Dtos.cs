using Moderation.Domain;

namespace Moderation.Application;

/// <summary>A rule as a response shows it (spec/features/05-moderation.md §1).</summary>
public sealed record RuleDto(string Code, string Title, string Description, IReadOnlyList<string> Keywords, bool Active)
{
    public static RuleDto From(Rule rule) => new(rule.Code, rule.Title, rule.Description, rule.Keywords, rule.Active);
}

/// <summary>An assessment as a response shows it (05 §3).</summary>
public sealed record AssessmentDto(
    Guid ReportId, Guid PostId, bool IsViolation, string? RuleCode, string Rationale, string Assessor, DateTime AssessedAt)
{
    public static AssessmentDto From(Assessment assessment) => new(
        assessment.ReportId, assessment.PostId, assessment.IsViolation, assessment.RuleCode,
        assessment.Rationale, assessment.Assessor, assessment.AssessedAt);
}

public abstract record AddRuleResult
{
    public sealed record Added(RuleDto Rule) : AddRuleResult;
    public sealed record Invalid : AddRuleResult;
    public sealed record CodeTaken : AddRuleResult;
}

public abstract record ReplaceRuleResult
{
    public sealed record Replaced(RuleDto Rule) : ReplaceRuleResult;
    public sealed record Invalid : ReplaceRuleResult;
    public sealed record NotFound : ReplaceRuleResult;
}
