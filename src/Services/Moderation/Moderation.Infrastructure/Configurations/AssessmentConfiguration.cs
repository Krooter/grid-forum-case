using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Moderation.Domain;

namespace Moderation.Infrastructure.Configurations;

public sealed class AssessmentConfiguration : IEntityTypeConfiguration<Assessment>
{
    public void Configure(EntityTypeBuilder<Assessment> assessment)
    {
        assessment.ToTable("assessments", table =>
            table.HasCheckConstraint("ck_assessments_assessor", "assessor IN ('claude', 'keywords')"));

        // One assessment per report (05 §3): the report id is the primary key, so the same
        // AssessReport handled twice, even at the same moment, leaves one row. rule_code isn't a
        // foreign key: the assessment stays when the rule is deleted later.
        assessment.HasKey(a => a.Id);
        assessment.Property(a => a.Id).HasColumnName("report_id").ValueGeneratedNever();
        assessment.Ignore(a => a.ReportId);

        assessment.HasIndex(a => a.AssessedAt).IsDescending().HasDatabaseName("ix_assessments_assessed_at");
    }
}
