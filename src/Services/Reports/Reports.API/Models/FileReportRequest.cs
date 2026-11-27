namespace Reports.API.Models;

/// <summary>The body of <c>POST /reports</c>. The reporter isn't in it: it is the caller, from the token.</summary>
public sealed record FileReportRequest(Guid ReportedUserId, Guid PostId, string? Reason);
