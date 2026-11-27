using Reports.Domain;

namespace Reports.Application;

/// <summary>A report as a response shows it (spec/features/03-reporting.md §4).</summary>
public record ReportDto(
    Guid Id, Guid ReporterId, Guid ReportedUserId, Guid PostId, string Reason,
    ReportStatus Status, string? RejectionReason, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static ReportDto From(Report report) => new(
        report.Id, report.ReporterId, report.ReportedUserId, report.PostId, report.Reason,
        report.Status, report.RejectionReason, report.CreatedAt, report.UpdatedAt);
}

public sealed record SagaStepDto(DateTime At, SagaState From, SagaState To, string Trigger);

public sealed record SagaDto(SagaState State, IReadOnlyList<SagaStepDto> History);

/// <summary>A report with the path its saga took.</summary>
public sealed record ReportDetailsDto(
    Guid Id, Guid ReporterId, Guid ReportedUserId, Guid PostId, string Reason,
    ReportStatus Status, string? RejectionReason, DateTime CreatedAt, DateTime UpdatedAt, SagaDto? Saga)
    : ReportDto(Id, ReporterId, ReportedUserId, PostId, Reason, Status, RejectionReason, CreatedAt, UpdatedAt);

public sealed record ReportedUserDto(
    Guid UserId, int AcceptedReports, int Threshold, DateTime? BlockRequestedAt, DateTime? BlockedAt, string? BlockFailure);

public abstract record FileReportResult
{
    public sealed record Filed(ReportDto Report) : FileReportResult;
    public sealed record Invalid : FileReportResult;
    public sealed record CannotReportSelf : FileReportResult;
    public sealed record ReporterBlocked : FileReportResult;
    public sealed record UserAlreadyBlocked : FileReportResult;
    public sealed record Duplicate(Guid ExistingReportId) : FileReportResult;
    public sealed record PostAlreadyReported : FileReportResult;
}

public enum WithdrawResult { Withdrawn, CallerBlocked, NotFound, Closed, BlockInProgress }
