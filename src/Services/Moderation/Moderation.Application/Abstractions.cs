using Moderation.Domain;

namespace Moderation.Application;

/// <summary>What the use cases need from storage for the forum rules. Implemented on EF Core in Moderation.Infrastructure.</summary>
public interface IRuleRepository
{
    /// <summary>Every rule, by code, inactive ones included.</summary>
    Task<IReadOnlyList<Rule>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The rules in force, by code. Only these are used in an assessment (05 §1).</summary>
    Task<IReadOnlyList<Rule>> ActiveAsync(CancellationToken cancellationToken);

    void Add(Rule rule);

    /// <summary>
    /// Replaces the title, the description, the keywords and the active flag of the stored rule that
    /// has the replacement's code, in one statement.
    /// </summary>
    /// <returns><c>false</c> when there is no such rule.</returns>
    Task<bool> ReplaceAsync(Rule replacement, CancellationToken cancellationToken);

    /// <summary>Deletes the rule with this code, if there is one.</summary>
    Task DeleteAsync(string code, CancellationToken cancellationToken);
}

public interface IAssessmentRepository
{
    Task<bool> ExistsAsync(Guid reportId, CancellationToken cancellationToken);

    Task<Assessment?> FindAsync(Guid reportId, CancellationToken cancellationToken);

    /// <summary>The newest 500 assessments, newest first.</summary>
    Task<IReadOnlyList<Assessment>> NewestAsync(CancellationToken cancellationToken);

    void Add(Assessment assessment);
}

/// <summary>What is assessed: the post, and the reporter's reason as context (05 §2).</summary>
public sealed record ReportedPost(string Title, string Content, string ReportReason);

/// <summary>
/// Decides whether a post breaks one of the given rules (05 §2). Two implementations: the keywords,
/// here, and Claude, in Moderation.Infrastructure because it calls the outside world.
/// </summary>
public interface IAssessor
{
    /// <param name="activeRules">The rules in force; an assessor never judges by any other.</param>
    Task<Verdict> AssessAsync(IReadOnlyList<Rule> activeRules, ReportedPost post, CancellationToken cancellationToken);
}
