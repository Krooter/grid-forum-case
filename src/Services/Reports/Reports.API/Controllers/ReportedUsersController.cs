using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reports.Application;

namespace Reports.API.Controllers;

/// <summary>The count per reported user, for support (spec/features/04-blocking.md §2).</summary>
[Route("reported-users")]
[Authorize(Policy = ForumAuth.SupportPolicy)]
public sealed class ReportedUsersController(ReportService reports) : ForumControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await reports.ReportedUsersAsync(cancellationToken));

    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> Get(Guid userId, CancellationToken cancellationToken) =>
        await reports.ReportedUserAsync(userId, cancellationToken) is { } reportedUser
            ? Ok(reportedUser)
            : NotFound("user-not-reported", "This user has no accepted report.");
}
