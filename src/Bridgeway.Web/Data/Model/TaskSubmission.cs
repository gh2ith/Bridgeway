using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Immutable student deliverable version with the company review of that version. Attached PDFs are file rows that point here.</summary>
public sealed class TaskSubmission
{
    public Guid SubmissionId { get; set; }
    public Guid TaskId { get; set; }
    public int VersionNumber { get; set; }
    public int TaskRevision { get; set; }
    public string? Description { get; set; }
    public string? WorkUrl { get; set; }
    public Guid SubmittedBy { get; set; }
    public DateTime SubmittedAt { get; set; }
    public string? Outcome { get; set; }
    public string? Feedback { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

internal sealed class TaskSubmissionConfiguration : IEntityTypeConfiguration<TaskSubmission>
{
    public void Configure(EntityTypeBuilder<TaskSubmission> builder)
    {
        builder.ToTable("TaskSubmission", "training", t =>
        {
            t.HasCheckConstraint("CK_TaskSubmission_Version", "[VersionNumber]>0 AND [TaskRevision]>0");
            t.HasCheckConstraint("CK_TaskSubmission_Link", "[WorkUrl] IS NULL OR [WorkUrl] LIKE N'https://%' OR [WorkUrl] LIKE N'http://%'");
            t.HasCheckConstraint("CK_TaskSubmission_Review", "([Outcome] IS NULL AND [Feedback] IS NULL AND [ReviewedBy] IS NULL AND [ReviewedAt] IS NULL) OR ([Outcome] IS NOT NULL AND [Outcome] IN (N'Completed',N'Changes requested') AND [ReviewedBy] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Outcome]=N'Completed' OR NULLIF(TRIM([Feedback]),N'') IS NOT NULL))");
        });
        builder.HasKey("SubmissionId").HasName("PK_TaskSubmission");
        builder.HasAlternateKey("TaskId", "VersionNumber").HasName("UQ_TaskSubmission_Version");
        builder.Property<Guid>("SubmissionId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("TaskId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("VersionNumber").HasColumnType("int").IsRequired();
        builder.Property<int>("TaskRevision").HasColumnType("int").IsRequired();
        builder.Property<string?>("Description").HasColumnType("nvarchar(3000)");
        builder.Property<string?>("WorkUrl").HasColumnType("nvarchar(2048)");
        builder.Property<Guid>("SubmittedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("SubmittedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<string?>("Outcome").HasColumnType("nvarchar(24)");
        builder.Property<string?>("Feedback").HasColumnType("nvarchar(3000)");
        builder.Property<Guid?>("ReviewedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("ReviewedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "SubmittedBy" }, "IX_TaskSubmission_SubmittedBy").HasDatabaseName("IX_TaskSubmission_SubmittedBy");
        builder.HasIndex(new[] { "ReviewedBy" }, "IX_TaskSubmission_ReviewedBy").HasDatabaseName("IX_TaskSubmission_ReviewedBy");
        builder.HasOne<WorkTask>().WithMany().HasForeignKey("TaskId").HasPrincipalKey("TaskId").HasConstraintName("FK_TaskSubmission_TaskId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("SubmittedBy").HasPrincipalKey("UserId").HasConstraintName("FK_TaskSubmission_SubmittedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("ReviewedBy").HasPrincipalKey("UserId").HasConstraintName("FK_TaskSubmission_ReviewedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
