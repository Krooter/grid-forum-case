using Moderation.Domain;

namespace Moderation.Application;

public sealed class KeywordAssessor : IAssessor
{
    public Task<Verdict> AssessAsync(IReadOnlyList<Rule> activeRules, ReportedPost post, CancellationToken cancellationToken) =>
        Task.FromResult(Assess(activeRules, post.Title, post.Content));

    public static Verdict Assess(IEnumerable<Rule> rules, string title, string content)
    {
        foreach (var rule in rules.Where(rule => rule.Active).OrderBy(rule => rule.Code, StringComparer.Ordinal))
        {
            if (rule.KeywordIn(title, content) is { } keyword)
                return new Verdict(true, rule.Code, $"The post contains \"{keyword}\", a keyword of the rule {rule.Code} ({rule.Title}).", AssessorNames.Keywords);
        }

        return new Verdict(false, null, "The post contains no keyword of an active rule.", AssessorNames.Keywords);
    }
}
