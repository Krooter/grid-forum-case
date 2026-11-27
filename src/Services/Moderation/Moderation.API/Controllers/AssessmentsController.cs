using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moderation.Application;

namespace Moderation.API.Controllers;

/// <summary>The stored assessments, for support (spec/features/05-moderation.md §3).</summary>
[Route("assessments")]
[Authorize(Policy = ForumAuth.SupportPolicy)]
public sealed class AssessmentsController(AssessmentService assessments) : ForumControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await assessments.NewestAsync(cancellationToken));

    [HttpGet("{reportId:guid}")]
    public async Task<IActionResult> Get(Guid reportId, CancellationToken cancellationToken) =>
        await assessments.FindAsync(reportId, cancellationToken) is { } assessment
            ? Ok(assessment)
            : NotFound("assessment-not-found", "This report has no assessment.");
}
