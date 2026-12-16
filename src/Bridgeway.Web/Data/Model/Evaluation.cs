using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>A final company evaluation, or the separate academic assessment bound to one. Versions are kept for the original placement.</summary>
public sealed class Evaluation
{
    public Guid EvaluationId { get; set; }
    public Guid PlacementId { get; set; }
    public string Kind { get; set; } = default!;
    public int VersionNumber { get; set; }
    public string? Comments { get; set; }
    public Guid SubmittedBy { get; set; }
    public DateTime SubmittedAt { get; set; }
    public byte? PerformanceScore { get; set; }
    public byte? ResponsibilityScore { get; set; }
    public byte? AccuracyScore { get; set; }
    public byte? AttendanceScore { get; set; }
    public byte? TeamworkScore { get; set; }
    public byte? AdaptabilityScore { get; set; }
    public byte? LearningScore { get; set; }
    public byte? CurriculumScore { get; set; }
    public Guid? SupervisorId { get; set; }
    public string? LearningOutcome { get; set; }
    public string? EngagementOutcome { get; set; }
    public string? EvidenceOutcome { get; set; }
    public Guid? CompanyEvaluationId { get; set; }
    public string? LinkedKind { get; set; }
    // The signer's drawn or typed signature for this version, with their name and title as they were at signing time.
    // Versions submitted before signatures existed stay unsigned until the author signs them.
    public string? SignerName { get; set; }
    public string? SignerTitle { get; set; }
    public byte[]? SignaturePng { get; set; }
    public DateTime? SignedAt { get; set; }
}

internal sealed class EvaluationConfiguration : IEntityTypeConfiguration<Evaluation>
{
    public void Configure(EntityTypeBuilder<Evaluation> builder)
    {
        builder.ToTable("Evaluation", "training", t =>
        {
            t.HasCheckConstraint("CK_Evaluation_Kind", "[Kind] IN (N'Company', N'Academic')");
            t.HasCheckConstraint("CK_Evaluation_CompanyForm", "[Kind]<>N'Company' OR ([PerformanceScore] BETWEEN 1 AND 5 AND [ResponsibilityScore] BETWEEN 1 AND 5 AND [AccuracyScore] BETWEEN 1 AND 5 AND [AttendanceScore] BETWEEN 1 AND 5 AND [TeamworkScore] BETWEEN 1 AND 5 AND [AdaptabilityScore] BETWEEN 1 AND 5 AND [LearningScore] BETWEEN 1 AND 5 AND [CurriculumScore] BETWEEN 1 AND 5 AND [SupervisorId] IS NULL AND [LearningOutcome] IS NULL AND [EngagementOutcome] IS NULL AND [EvidenceOutcome] IS NULL AND [CompanyEvaluationId] IS NULL AND [LinkedKind] IS NULL)");
            t.HasCheckConstraint("CK_Evaluation_AcademicForm", "[Kind]<>N'Academic' OR ([PerformanceScore] IS NULL AND [ResponsibilityScore] IS NULL AND [AccuracyScore] IS NULL AND [AttendanceScore] IS NULL AND [TeamworkScore] IS NULL AND [AdaptabilityScore] IS NULL AND [LearningScore] IS NULL AND [CurriculumScore] IS NULL AND [SupervisorId] IS NOT NULL AND NULLIF(LTRIM(RTRIM([Comments])),N'') IS NOT NULL AND [LearningOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [EngagementOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [EvidenceOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [CompanyEvaluationId] IS NOT NULL AND [LinkedKind]=N'Company')");
            t.HasCheckConstraint("CK_Evaluation_Version", "[VersionNumber]>0");
        });
        builder.HasKey("EvaluationId").HasName("PK_Evaluation");
        builder.HasAlternateKey("PlacementId", "Kind", "VersionNumber").HasName("UQ_Evaluation_Version");
        builder.HasAlternateKey("EvaluationId", "PlacementId", "Kind").HasName("UQ_Evaluation_Scope");
        builder.Property<Guid>("EvaluationId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("PlacementId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<int>("VersionNumber").HasColumnType("int").IsRequired();
        builder.Property<string?>("Comments").HasColumnType("nvarchar(3000)");
        builder.Property<Guid>("SubmittedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("SubmittedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte?>("PerformanceScore").HasColumnType("tinyint");
        builder.Property<byte?>("ResponsibilityScore").HasColumnType("tinyint");
        builder.Property<byte?>("AccuracyScore").HasColumnType("tinyint");
        builder.Property<byte?>("AttendanceScore").HasColumnType("tinyint");
        builder.Property<byte?>("TeamworkScore").HasColumnType("tinyint");
        builder.Property<byte?>("AdaptabilityScore").HasColumnType("tinyint");
        builder.Property<byte?>("LearningScore").HasColumnType("tinyint");
        builder.Property<byte?>("CurriculumScore").HasColumnType("tinyint");
        builder.Property<Guid?>("SupervisorId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("LearningOutcome").HasColumnType("nvarchar(24)");
        builder.Property<string?>("EngagementOutcome").HasColumnType("nvarchar(24)");
        builder.Property<string?>("EvidenceOutcome").HasColumnType("nvarchar(24)");
        builder.Property<Guid?>("CompanyEvaluationId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("LinkedKind").HasColumnType("nvarchar(16)");
        builder.Property<string?>("SignerName").HasColumnType("nvarchar(160)");
        builder.Property<string?>("SignerTitle").HasColumnType("nvarchar(400)");
        builder.Property<byte[]?>("SignaturePng").HasColumnType("varbinary(max)");
        builder.Property<DateTime?>("SignedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "SubmittedBy" }, "IX_Evaluation_SubmittedBy").HasDatabaseName("IX_Evaluation_SubmittedBy");
        builder.HasIndex(new[] { "SupervisorId" }, "IX_Evaluation_SupervisorId").HasDatabaseName("IX_Evaluation_SupervisorId");
        builder.HasIndex(new[] { "CompanyEvaluationId", "PlacementId", "LinkedKind" }, "IX_Evaluation_CompanyEvaluationId_PlacementId_LinkedKind").HasDatabaseName("IX_Evaluation_CompanyEvaluationId_PlacementId_LinkedKind");
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_Evaluation_PlacementId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("SubmittedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Evaluation_SubmittedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Supervisor>().WithMany().HasForeignKey("SupervisorId").HasPrincipalKey("SupervisorId").HasConstraintName("FK_Evaluation_SupervisorId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
