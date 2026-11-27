using Forum.Common.Domain;

namespace Moderation.Domain;

/// <summary>The names of the two assessors, as an assessment and <c>ReportAssessed</c> carry them (05 §2).</summary>
public static class AssessorNames
{
    public const string Claude = "claude";
    public const string Keywords = "keywords";

    public static bool IsKnown(string name) => name is Claude or Keywords;
}

/// <summary>The verdict on a post. <see cref="Assessor"/> names the assessor that produced it.</summary>
public sealed record Verdict(bool IsViolation, string? RuleCode, string Rationale, string Assessor);

/// <summary>
/// What was decided about one report (05 §3). The report id is the assessment's id: a report has
/// one assessment, and it is never changed. The rule's code isn't a reference to the rule: the
/// assessment is a record of what was decided, and stays when the rule is deleted later.
/// </summary>
public sealed class Assessment : Entity<Guid>, IAggregateRoot
{
    private Assessment() { } // EF Core

    public Guid ReportId => Id;
    public Guid PostId { get; private set; }
    public bool IsViolation { get; private set; }
    public string? RuleCode { get; private set; }
    public string Rationale { get; private set; } = "";
    public string Assessor { get; private set; } = "";
    public DateTime AssessedAt { get; private set; }

    public static Assessment Record(Guid reportId, Guid postId, Verdict verdict, DateTime now)
    {
        if (!AssessorNames.IsKnown(verdict.Assessor))
            throw new ArgumentException($"'{verdict.Assessor}' isn't an assessor.", nameof(verdict));

        return new Assessment
        {
            Id = reportId, PostId = postId, IsViolation = verdict.IsViolation, RuleCode = verdict.RuleCode,
            Rationale = verdict.Rationale, Assessor = verdict.Assessor, AssessedAt = now,
        };
    }
}
