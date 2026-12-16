using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>A planned CV comparison records its exact inputs and model configuration. A successful run holds its role-fit score.</summary>
public sealed class CvMatchRun
{
    public Guid RunId { get; set; }
    public Guid StudentId { get; set; }
    public Guid CvFileId { get; set; }
    public Guid ListingId { get; set; }
    public int ListingRevision { get; set; }
    public string Provider { get; set; } = default!;
    public string ModelName { get; set; } = default!;
    public string ModelVersion { get; set; } = default!;
    public string PromptVersion { get; set; } = default!;
    public string? Configuration { get; set; }
    public string Status { get; set; } = "Pending";
    public string RequestKey { get; set; } = default!;
    public string? FailureReason { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public decimal? RoleFitScore { get; set; }
    public string? Summary { get; set; }
    public DateTime? AnalyzedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class CvMatchRunConfiguration : IEntityTypeConfiguration<CvMatchRun>
{
    public void Configure(EntityTypeBuilder<CvMatchRun> builder)
    {
        builder.ToTable("CvMatchRun", "ai", t =>
        {
            t.HasCheckConstraint("CK_CvMatchRun_Status", "[Status] IN (N'Pending', N'Running', N'Succeeded', N'Failed', N'Cancelled')");
            t.HasCheckConstraint("CK_CvMatchRun_Config", "[Configuration] IS NULL OR ISJSON([Configuration])=1");
            t.HasCheckConstraint("CK_CvMatchRun_Result", "([Status]=N'Succeeded' AND [RoleFitScore] IS NOT NULL AND [RoleFitScore] BETWEEN 0 AND 100 AND [AnalyzedAt] IS NOT NULL AND [FinishedAt] IS NOT NULL AND [FailureReason] IS NULL) OR ([Status]<>N'Succeeded' AND [RoleFitScore] IS NULL AND [Summary] IS NULL AND [AnalyzedAt] IS NULL)");
        });
        builder.HasKey("RunId").HasName("PK_CvMatchRun");
        builder.HasAlternateKey("StudentId", "RequestKey").HasName("UQ_CvMatchRun_Request");
        builder.Property<Guid>("RunId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CvFileId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("ListingId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("ListingRevision").HasColumnType("int").IsRequired();
        builder.Property<string>("Provider").HasColumnType("nvarchar(80)").IsRequired();
        builder.Property<string>("ModelName").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("ModelVersion").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("PromptVersion").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string?>("Configuration").HasColumnType("nvarchar(4000)");
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Pending'");
        builder.Property<string>("RequestKey").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string?>("FailureReason").HasColumnType("nvarchar(1000)");
        builder.Property<DateTime>("RequestedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("StartedAt").HasColumnType("datetime2(3)");
        builder.Property<DateTime?>("FinishedAt").HasColumnType("datetime2(3)");
        builder.Property<decimal?>("RoleFitScore").HasColumnType("decimal(5,2)");
        builder.Property<string?>("Summary").HasColumnType("nvarchar(3000)");
        builder.Property<DateTime?>("AnalyzedAt").HasColumnType("datetime2(3)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "CvFileId" }, "IX_CvMatchRun_CvFileId").HasDatabaseName("IX_CvMatchRun_CvFileId");
        builder.HasIndex(new[] { "ListingId" }, "IX_CvMatchRun_ListingId").HasDatabaseName("IX_CvMatchRun_ListingId");
        builder.HasOne<Student>().WithMany().HasForeignKey("StudentId").HasPrincipalKey("StudentId").HasConstraintName("FK_CvMatchRun_StudentId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<FileAsset>().WithMany().HasForeignKey("CvFileId").HasPrincipalKey("FileId").HasConstraintName("FK_CvMatchRun_CvFileId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Listing>().WithMany().HasForeignKey("ListingId").HasPrincipalKey("ListingId").HasConstraintName("FK_CvMatchRun_ListingId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
