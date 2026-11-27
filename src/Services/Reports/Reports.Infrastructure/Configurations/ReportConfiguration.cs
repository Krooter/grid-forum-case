using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reports.Domain;

namespace Reports.Infrastructure.Configurations;

public sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    private const string LiveReportIndex = "ux_reports_live_per_reporter_and_user";
    private const string ReporterPostIndex = "ux_reports_reporter_post";

    public void Configure(EntityTypeBuilder<Report> report)
    {
        report.ToTable("reports", table =>
        {
            table.HasCheckConstraint("ck_reports_reason_length", "char_length(reason) BETWEEN 1 AND 1000");
            table.HasCheckConstraint("ck_reports_status", "status IN ('Pending', 'Accepted', 'Rejected', 'Withdrawn', 'Resolved')");
            table.HasCheckConstraint("ck_reports_not_self", "reporter_id <> reported_user_id");
        });
        report.HasKey(r => r.Id);
        report.Property(r => r.Id).ValueGeneratedNever();
        report.Property(r => r.Status).HasConversion<string>();

        report.HasIndex(r => new { r.ReporterId, r.ReportedUserId })
            .IsUnique()
            .HasFilter("status IN ('Pending', 'Accepted')")
            .HasDatabaseName(LiveReportIndex);

        report.HasIndex(r => new { r.ReporterId, r.PostId }).IsUnique().HasDatabaseName(ReporterPostIndex);
        report.HasIndex(r => new { r.ReportedUserId, r.Status });
    }
}

public sealed class ReportSagaConfiguration : IEntityTypeConfiguration<ReportSaga>
{
    public void Configure(EntityTypeBuilder<ReportSaga> saga)
    {
        saga.ToTable("report_sagas", table => table.HasCheckConstraint(
            "ck_report_sagas_state",
            "state IN ('ValidatingPost', 'AssessingContent', 'BlockingUser', 'Completed', 'Rejected', 'Failed', 'Cancelled')"));
        saga.HasKey(s => s.Id);
        saga.Property(s => s.Id).HasColumnName("report_id").ValueGeneratedNever();
        saga.Ignore(s => s.ReportId);
        saga.Property(s => s.State).HasConversion<string>();
        saga.HasOne<Report>().WithOne().HasForeignKey<ReportSaga>(s => s.Id);

        saga.HasMany(s => s.History).WithOne().HasForeignKey(step => step.ReportId);
        saga.Navigation(s => s.History).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class SagaStepConfiguration : IEntityTypeConfiguration<SagaStep>
{
    public void Configure(EntityTypeBuilder<SagaStep> step)
    {
        step.ToTable("report_saga_steps");
        step.HasKey(s => s.Id);
        step.Property(s => s.Id).UseIdentityByDefaultColumn();
        step.Property(s => s.From).HasColumnName("from_state").HasConversion<string>();
        step.Property(s => s.To).HasColumnName("to_state").HasConversion<string>();
    }
}

public sealed class ReportedUserConfiguration : IEntityTypeConfiguration<ReportedUser>
{
    public void Configure(EntityTypeBuilder<ReportedUser> reportedUser)
    {
        reportedUser.ToTable("reported_users");
        reportedUser.HasKey(u => u.Id);
        reportedUser.Property(u => u.Id).HasColumnName("user_id").ValueGeneratedNever();
        reportedUser.Ignore(u => u.UserId);
        reportedUser.Ignore(u => u.IsBlocked);
        reportedUser.Ignore(u => u.BlockInProgress);
        reportedUser.Ignore(u => u.BlockReason);
    }
}
