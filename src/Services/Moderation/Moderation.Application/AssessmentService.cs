namespace Moderation.Application;

/// <summary>The use cases behind the assessments API of spec/features/05-moderation.md §3.</summary>
public sealed class AssessmentService(IAssessmentRepository assessments)
{
    public async Task<IReadOnlyList<AssessmentDto>> NewestAsync(CancellationToken cancellationToken) =>
        (await assessments.NewestAsync(cancellationToken)).Select(AssessmentDto.From).ToList();

    public async Task<AssessmentDto?> FindAsync(Guid reportId, CancellationToken cancellationToken) =>
        await assessments.FindAsync(reportId, cancellationToken) is { } assessment ? AssessmentDto.From(assessment) : null;
}
