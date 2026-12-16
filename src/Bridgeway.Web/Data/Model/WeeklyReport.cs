using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Immutable company report submission; each revision is another report version.</summary>
public sealed class WeeklyReport
{
    public Guid ReportId { get; set; }
    public Guid WeekId { get; set; }
    public int SubmissionNumber { get; set; }
    public int PlanRevision { get; set; }
    public int ReportedHours { get; set; }
    public string CompanyFeedback { get; set; } = default!;
    public Guid SubmittedBy { get; set; }
    public DateTime SubmittedAt { get; set; }
    public string ObjectivesJson { get; set; } = "[]";
    public Guid? SupervisorId { get; set; }
    public string? Decision { get; set; }
    public string? Notes { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

internal sealed class WeeklyReportConfiguration : IEntityTypeConfiguration<WeeklyReport>
{
    public void Configure(EntityTypeBuilder<WeeklyReport> builder)
    {
        builder.ToTable("WeeklyReport", "training", t =>
        {
            t.HasCheckConstraint("CK_WeeklyReport_ObjectivesJson", "ISJSON([ObjectivesJson], ARRAY)=1");
            t.HasCheckConstraint("CK_WeeklyReport_Content", "[SubmissionNumber]>0 AND [PlanRevision]>0 AND [ReportedHours] BETWEEN 1 AND 168 AND LEN(LTRIM(RTRIM([CompanyFeedback])))>0");
            t.HasCheckConstraint("CK_WeeklyReport_Review", "([Decision] IS NULL AND [SupervisorId] IS NULL AND [Notes] IS NULL AND [ReviewedAt] IS NULL) OR ([Decision] IS NOT NULL AND [Decision] IN (N'Verified',N'Revision requested') AND [SupervisorId] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Decision]=N'Verified' OR NULLIF(TRIM([Notes]),N'') IS NOT NULL))");
        });
        builder.HasKey("ReportId").HasName("PK_WeeklyReport");
        builder.HasAlternateKey("WeekId", "SubmissionNumber").HasName("UQ_WeeklyReport_Version");
        builder.HasAlternateKey("ReportId", "WeekId").HasName("UQ_WeeklyReport_Scope");
        builder.Property<Guid>("ReportId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("WeekId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("SubmissionNumber").HasColumnType("int").IsRequired();
        builder.Property<int>("PlanRevision").HasColumnType("int").IsRequired();
        builder.Property<int>("ReportedHours").HasColumnType("int").IsRequired();
        builder.Property<string>("CompanyFeedback").HasColumnType("nvarchar(3000)").IsRequired();
        builder.Property<Guid>("SubmittedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("SubmittedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<string>("ObjectivesJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<Guid?>("SupervisorId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("Decision").HasColumnType("nvarchar(20)");
        builder.Property<string?>("Notes").HasColumnType("nvarchar(3000)");
        builder.Property<DateTime?>("ReviewedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "WeekId" }, "UX_WeeklyReport_VerifiedWeek").HasDatabaseName("UX_WeeklyReport_VerifiedWeek").IsUnique().HasFilter("[Decision]=N'Verified'");
        builder.HasIndex(new[] { "SubmittedBy" }, "IX_WeeklyReport_SubmittedBy").HasDatabaseName("IX_WeeklyReport_SubmittedBy");
        builder.HasIndex(new[] { "SupervisorId" }, "IX_WeeklyReport_SupervisorId").HasDatabaseName("IX_WeeklyReport_SupervisorId");
        builder.HasIndex(new[] { "WeekId", "ReportedHours" }, "IX_WeeklyReport_WeekId_ReportedHours").HasDatabaseName("IX_WeeklyReport_WeekId_ReportedHours");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("SubmittedBy").HasPrincipalKey("UserId").HasConstraintName("FK_WeeklyReport_SubmittedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Supervisor>().WithMany().HasForeignKey("SupervisorId").HasPrincipalKey("SupervisorId").HasConstraintName("FK_WeeklyReport_SupervisorId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<PlacementWeek>().WithMany().HasForeignKey("WeekId", "ReportedHours").HasPrincipalKey("WeekId", "AllocatedHours").HasConstraintName("FK_WeeklyReport_WeekId_ReportedHours").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
