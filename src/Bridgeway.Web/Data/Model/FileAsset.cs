using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>File metadata for CVs and training files. MetadataOnly rows have no server content.</summary>
public sealed class FileAsset
{
    public Guid FileId { get; set; }
    public Guid OwnerId { get; set; }
    public string Purpose { get; set; } = default!;
    public Guid? TaskId { get; set; }
    public Guid? SubmissionId { get; set; }
    public string FileName { get; set; } = default!;
    public string MediaType { get; set; } = default!;
    public long ByteSize { get; set; }
    public string StorageState { get; set; } = "MetadataOnly";
    public string? StorageProvider { get; set; }
    public string? StorageKey { get; set; }
    public byte[]? Content { get; set; }
    public byte[]? Sha256 { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RemovedAt { get; set; }
}

internal sealed class FileAssetConfiguration : IEntityTypeConfiguration<FileAsset>
{
    public void Configure(EntityTypeBuilder<FileAsset> builder)
    {
        builder.ToTable("FileAsset", "core", t =>
        {
            t.HasCheckConstraint("CK_FileAsset_Purpose", "[Purpose] IN (N'Cv', N'TaskAttachment', N'Submission')");
            t.HasCheckConstraint("CK_FileAsset_StorageState", "[StorageState] IN (N'MetadataOnly', N'Available', N'Quarantined', N'Deleted')");
            t.HasCheckConstraint("CK_FileAsset_Size", "[ByteSize]>0");
            t.HasCheckConstraint("CK_FileAsset_Reference", "[StorageState]<>N'Available' OR ([StorageProvider] IS NOT NULL AND [StorageKey] IS NOT NULL AND [Sha256] IS NOT NULL)");
            t.HasCheckConstraint("CK_FileAsset_Owner", "([Purpose]=N'Cv' AND [TaskId] IS NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'TaskAttachment' AND [TaskId] IS NOT NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'Submission' AND [SubmissionId] IS NOT NULL AND [TaskId] IS NULL)");
        });
        builder.HasKey("FileId").HasName("PK_FileAsset");
        builder.Property<Guid>("FileId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("OwnerId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Purpose").HasColumnType("nvarchar(20)").IsRequired();
        builder.Property<Guid?>("TaskId").HasColumnType("uniqueidentifier");
        builder.Property<Guid?>("SubmissionId").HasColumnType("uniqueidentifier");
        builder.Property<string>("FileName").HasColumnType("nvarchar(255)").IsRequired();
        builder.Property<string>("MediaType").HasColumnType("nvarchar(120)").IsRequired();
        builder.Property<long>("ByteSize").HasColumnType("bigint").IsRequired();
        builder.Property<string>("StorageState").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'MetadataOnly'");
        builder.Property<string?>("StorageProvider").HasColumnType("nvarchar(40)");
        builder.Property<string?>("StorageKey").HasColumnType("nvarchar(512)");
        builder.Property<byte[]?>("Content").HasColumnType("varbinary(max)");
        builder.Property<byte[]?>("Sha256").HasColumnType("binary(32)");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("RemovedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "OwnerId" }, "IX_FileAsset_OwnerId").HasDatabaseName("IX_FileAsset_OwnerId");
        builder.HasIndex(new[] { "TaskId" }, "IX_FileAsset_TaskId").HasDatabaseName("IX_FileAsset_TaskId");
        builder.HasIndex(new[] { "SubmissionId" }, "IX_FileAsset_SubmissionId").HasDatabaseName("IX_FileAsset_SubmissionId");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("OwnerId").HasPrincipalKey("UserId").HasConstraintName("FK_FileAsset_OwnerId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<WorkTask>().WithMany().HasForeignKey("TaskId").HasPrincipalKey("TaskId").HasConstraintName("FK_FileAsset_TaskId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<TaskSubmission>().WithMany().HasForeignKey("SubmissionId").HasPrincipalKey("SubmissionId").HasConstraintName("FK_FileAsset_SubmissionId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
