using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Placement agreement and retained outcome, including the completion approval and certificate snapshot. One active placement per student; every placement has a distinct application.</summary>
public sealed class Placement
{
    public Guid PlacementId { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid StudentId { get; set; }
    public Guid CollegeId { get; set; }
    public Guid CompanyId { get; set; }
    public string RoleTitle { get; set; } = default!;
    public int RequiredHours { get; set; }
    public int MinimumWeeks { get; set; }
    public int? MaximumWeeklyHours { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string Status { get; set; } = "Active";
    public string? EndReason { get; set; }
    /// <summary>Withdrawal, Termination or Transfer for a placement ended early; null for older ended placements and any other status.</summary>
    public string? EndType { get; set; }
    public Guid ActivatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
    public Guid? ApprovedAssessmentId { get; set; }
    public string? ApprovedAssessmentKind { get; set; }
    public Guid? CompletionApprovedBy { get; set; }
    public DateTime? CompletionApprovedAt { get; set; }
    public string? CertificateSerial { get; set; }
    public DateTime? CertificateIssuedAt { get; set; }
    public string? CertificateJson { get; set; }
}

internal sealed class PlacementConfiguration : IEntityTypeConfiguration<Placement>
{
    public void Configure(EntityTypeBuilder<Placement> builder)
    {
        builder.ToTable("Placement", "training", t =>
        {
            t.HasCheckConstraint("CK_Placement_EndType", "[EndType] IS NULL OR ([Status]=N'Left' AND [EndType] IN (N'Withdrawal', N'Termination', N'Transfer'))");
            t.HasCheckConstraint("CK_Placement_Status", "[Status] IN (N'Active', N'Completed', N'Left')");
            t.HasCheckConstraint("CK_Placement_Dates", "([EndDate] IS NULL OR [EndDate]>=[StartDate]) AND ([Status]=N'Active' OR [EndDate] IS NOT NULL)");
            t.HasCheckConstraint("CK_Placement_Requirement", "[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)");
            t.HasCheckConstraint("CK_Placement_Certificate", "([ApprovedAssessmentId] IS NULL AND [ApprovedAssessmentKind] IS NULL AND [CompletionApprovedBy] IS NULL AND [CompletionApprovedAt] IS NULL AND [CertificateSerial] IS NULL AND [CertificateIssuedAt] IS NULL AND [CertificateJson] IS NULL) OR ([Status]=N'Completed' AND [ApprovedAssessmentId] IS NOT NULL AND [ApprovedAssessmentKind]=N'Academic' AND [CompletionApprovedBy] IS NOT NULL AND [CompletionApprovedAt] IS NOT NULL AND [CertificateSerial] IS NOT NULL AND [CertificateIssuedAt] IS NOT NULL AND ISJSON([CertificateJson], OBJECT)=1)");
        });
        builder.HasKey("PlacementId").HasName("PK_Placement");
        builder.HasAlternateKey("ApplicationId").HasName("UQ_Placement_Application");
        builder.HasAlternateKey("PlacementId", "StudentId", "CollegeId", "CompanyId").HasName("UQ_Placement_Scope");
        builder.Property<Guid>("PlacementId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CompanyId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("RoleTitle").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<int>("RequiredHours").HasColumnType("int").IsRequired();
        builder.Property<int>("MinimumWeeks").HasColumnType("int").IsRequired();
        builder.Property<int?>("MaximumWeeklyHours").HasColumnType("int");
        builder.Property<DateOnly>("StartDate").HasColumnType("date").IsRequired();
        builder.Property<DateOnly?>("EndDate").HasColumnType("date");
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Active'");
        builder.Property<string?>("EndReason").HasColumnType("nvarchar(1500)");
        builder.Property<string?>("EndType").HasColumnType("nvarchar(16)");
        builder.Property<Guid>("ActivatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.Property<Guid?>("ApprovedAssessmentId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("ApprovedAssessmentKind").HasColumnType("nvarchar(16)");
        builder.Property<Guid?>("CompletionApprovedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("CompletionApprovedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("CertificateSerial").HasColumnType("nvarchar(40)");
        builder.Property<DateTime?>("CertificateIssuedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("CertificateJson").HasColumnType("nvarchar(max)");
        builder.HasIndex(new[] { "StudentId" }, "UX_Placement_ActiveStudent").HasDatabaseName("UX_Placement_ActiveStudent").IsUnique().HasFilter("[Status]=N'Active'");
        builder.HasIndex(new[] { "CertificateSerial" }, "UX_Placement_CertificateSerial").HasDatabaseName("UX_Placement_CertificateSerial").IsUnique().HasFilter("[CertificateSerial] IS NOT NULL");
        builder.HasIndex(new[] { "ApplicationId", "StudentId", "CollegeId", "CompanyId" }, "IX_Placement_ApplicationId_StudentId_CollegeId_CompanyId").HasDatabaseName("IX_Placement_ApplicationId_StudentId_CollegeId_CompanyId");
        builder.HasIndex(new[] { "ActivatedBy" }, "IX_Placement_ActivatedBy").HasDatabaseName("IX_Placement_ActivatedBy");
        builder.HasIndex(new[] { "CompletionApprovedBy" }, "IX_Placement_CompletionApprovedBy").HasDatabaseName("IX_Placement_CompletionApprovedBy");
        builder.HasIndex(new[] { "ApprovedAssessmentId", "PlacementId", "ApprovedAssessmentKind" }, "IX_Placement_ApprovedAssessmentId_PlacementId_ApprovedAssessmentKind").HasDatabaseName("IX_Placement_ApprovedAssessmentId_PlacementId_ApprovedAssessmentKind");
        builder.HasOne<Application>().WithMany().HasForeignKey("ApplicationId", "StudentId", "CollegeId", "CompanyId").HasPrincipalKey("ApplicationId", "StudentId", "CollegeId", "CompanyId").HasConstraintName("FK_Placement_ApplicationId_StudentId_CollegeId_CompanyId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("ActivatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Placement_ActivatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CompletionApprovedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Placement_CompletionApprovedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
