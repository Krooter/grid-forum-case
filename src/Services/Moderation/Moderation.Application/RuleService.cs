using Forum.Common.Domain;
using Moderation.Domain;

namespace Moderation.Application;

/// <summary>The use cases behind the rules API of spec/features/05-moderation.md §1.</summary>
public sealed class RuleService(IRuleRepository rules, IUnitOfWork unitOfWork, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<RuleDto>> ListAsync(CancellationToken cancellationToken) =>
        (await rules.ListAsync(cancellationToken)).Select(RuleDto.From).ToList();

    public async Task<AddRuleResult> AddAsync(
        string? code, string? title, string? description, IEnumerable<string?>? keywords, bool? active, CancellationToken cancellationToken)
    {
        if (Rule.Create(code, title, description, keywords, active, Now) is not { } rule) return new AddRuleResult.Invalid();

        rules.Add(rule);
        try
        {
            // No "is the code free?" query first: the primary key answers (C-05).
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            return new AddRuleResult.CodeTaken();
        }

        return new AddRuleResult.Added(RuleDto.From(rule));
    }

    /// <param name="code">The code in the path is the rule; one in the body is ignored.</param>
    public async Task<ReplaceRuleResult> ReplaceAsync(
        string code, string? title, string? description, IEnumerable<string?>? keywords, bool? active, CancellationToken cancellationToken)
    {
        if (Rule.Create(code, title, description, keywords, active, Now) is not { } replacement) return new ReplaceRuleResult.Invalid();

        return await rules.ReplaceAsync(replacement, cancellationToken)
            ? new ReplaceRuleResult.Replaced(RuleDto.From(replacement))
            : new ReplaceRuleResult.NotFound();
    }

    /// <summary>Whether or not the rule was there: deleting twice ends in the same place.</summary>
    public Task DeleteAsync(string code, CancellationToken cancellationToken) => rules.DeleteAsync(code, cancellationToken);
}
