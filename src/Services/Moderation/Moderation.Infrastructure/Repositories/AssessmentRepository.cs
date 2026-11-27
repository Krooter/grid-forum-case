using Microsoft.EntityFrameworkCore;
using Moderation.Application;
using Moderation.Domain;

namespace Moderation.Infrastructure.Repositories;

public sealed class AssessmentRepository(ModerationDbContext db) : IAssessmentRepository
{
    public Task<bool> ExistsAsync(Guid reportId, CancellationToken cancellationToken) =>
        db.Assessments.AnyAsync(assessment => assessment.Id == reportId, cancellationToken);

    public Task<Assessment?> FindAsync(Guid reportId, CancellationToken cancellationToken) =>
        db.Assessments.AsNoTracking().SingleOrDefaultAsync(assessment => assessment.Id == reportId, cancellationToken);

    public async Task<IReadOnlyList<Assessment>> NewestAsync(CancellationToken cancellationToken) =>
        await db.Assessments.AsNoTracking()
            .OrderByDescending(assessment => assessment.AssessedAt).ThenByDescending(assessment => assessment.Id)
            .Take(500)
            .ToListAsync(cancellationToken);

    public void Add(Assessment assessment) => db.Assessments.Add(assessment);
}
