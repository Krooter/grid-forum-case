using Forum.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reports.API.Models;
using Reports.Application;
using Reports.Domain;

namespace Reports.API.Controllers;

/// <summary>The HTTP API of spec/features/03-reporting.md. The use cases are in <see cref="ReportService"/>.</summary>
[Route("reports")]
[Authorize]
public sealed class ReportsController(ReportService reports) : ForumControllerBase
{
    [HttpPost]
    public async Task<IActionResult> File(FileReportRequest request, CancellationToken cancellationToken) =>
        await reports.FileAsync(CallerId, request.ReportedUserId, request.PostId, request.Reason, cancellationToken) switch
        {
            // 202: the report is stored; the post and the rules are checked afterwards (D-17).
            FileReportResult.Filed filed => Accepted($"/reports/{filed.Report.Id}", filed.Report),
            FileReportResult.Invalid => BadRequest("invalid-report", $"A report needs reportedUserId, postId and a reason of 1 to {Report.MaxReasonLength} characters."),
            FileReportResult.CannotReportSelf => BadRequest("cannot-report-self", "You can't report yourself."),
            FileReportResult.ReporterBlocked => Forbidden("account-blocked", "Your account is blocked."),
            FileReportResult.UserAlreadyBlocked => Conflict("user-already-blocked", "This account is blocked already."),
            FileReportResult.Duplicate duplicate => Conflict("duplicate-report", "You have already reported this user.", new { reportId = duplicate.ExistingReportId }),
            _ => Conflict("post-already-reported", "You have already reported this post."),
        };

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken) =>
        Ok(await reports.ListAsync(reporterId: CallerId, reportedUserId: null, status: null, cancellationToken));

    [HttpGet]
    [Authorize(Policy = ForumAuth.SupportPolicy)]
    public async Task<IActionResult> List([FromQuery] Guid? reportedUserId, [FromQuery] ReportStatus? status, CancellationToken cancellationToken) =>
        Ok(await reports.ListAsync(reporterId: null, reportedUserId, status, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        await reports.GetAsync(id, CallerId, User.IsSupport(), cancellationToken) is { } report
            ? Ok(report)
            : NotFound("report-not-found", "No such report.");

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken cancellationToken) =>
        await reports.WithdrawAsync(id, CallerId, cancellationToken) switch
        {
            WithdrawResult.Withdrawn => NoContent(),
            WithdrawResult.CallerBlocked => Forbidden("account-blocked", "Your account is blocked."),
            WithdrawResult.NotFound => NotFound("report-not-found", "No such report."),
            WithdrawResult.BlockInProgress => Conflict("block-in-progress", "The block of this user has been requested; the report can't be withdrawn."),
            _ => Conflict("report-closed", "Only a pending or accepted report can be withdrawn."),
        };
}
