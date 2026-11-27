using Microsoft.EntityFrameworkCore;
using Moderation.Application;
using Moderation.Domain;

namespace Moderation.Infrastructure.Repositories;

public sealed class RuleRepository(ModerationDbContext db) : IRuleRepository
{
    public async Task<IReadOnlyList<Rule>> ListAsync(CancellationToken cancellationToken) =>
        await db.Rules.AsNoTracking().OrderBy(rule => rule.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Rule>> ActiveAsync(CancellationToken cancellationToken) =>
        await db.Rules.AsNoTracking().Where(rule => rule.Active).OrderBy(rule => rule.Id).ToListAsync(cancellationToken);

    public void Add(Rule rule) => db.Rules.Add(rule);

    // One UPDATE, as a replacement is one change: the row is there and replaced, or it isn't.
    public async Task<bool> ReplaceAsync(Rule replacement, CancellationToken cancellationToken) =>
        await db.Rules
            .Where(rule => rule.Id == replacement.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(rule => rule.Title, replacement.Title)
                    .SetProperty(rule => rule.Description, replacement.Description)
                    .SetProperty(rule => rule.Keywords, replacement.Keywords)
                    .SetProperty(rule => rule.Active, replacement.Active)
                    .SetProperty(rule => rule.UpdatedAt, replacement.UpdatedAt),
                cancellationToken) > 0;

    public Task DeleteAsync(string code, CancellationToken cancellationToken) =>
        db.Rules.Where(rule => rule.Id == code).ExecuteDeleteAsync(cancellationToken);
}
