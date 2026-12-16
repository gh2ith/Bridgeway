using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Student correction concern, resolved explicitly by a host-company correction.</summary>
public sealed class CorrectionRequest
{
    public Guid RequestId { get; set; }
    public Guid RecordId { get; set; }
    public Guid StudentId { get; set; }
    public string Reason { get; set; } = default!;
    public DateTime RequestedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public Guid? ResolvedBy { get; set; }
}

internal sealed class CorrectionRequestConfiguration : IEntityTypeConfiguration<CorrectionRequest>
{
    public void Configure(EntityTypeBuilder<CorrectionRequest> builder)
    {
        builder.ToTable("CorrectionRequest", "attendance", t =>
        {
            t.HasCheckConstraint("CK_CorrectionRequest_Reason", "NULLIF(LTRIM(RTRIM([Reason])),N'') IS NOT NULL");
        });
        builder.HasKey("RequestId").HasName("PK_CorrectionRequest");
        builder.Property<Guid>("RequestId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("RecordId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Reason").HasColumnType("nvarchar(1000)").IsRequired();
        builder.Property<DateTime>("RequestedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("ResolvedAt").HasColumnType("datetime2(3)");
        builder.Property<Guid?>("ResolvedBy").HasColumnType("uniqueidentifier");
        builder.HasIndex(new[] { "RecordId" }, "UX_CorrectionRequest_OpenRecord").HasDatabaseName("UX_CorrectionRequest_OpenRecord").IsUnique().HasFilter("[ResolvedAt] IS NULL");
        builder.HasIndex(new[] { "RecordId" }, "IX_CorrectionRequest_RecordId").HasDatabaseName("IX_CorrectionRequest_RecordId");
        builder.HasIndex(new[] { "StudentId" }, "IX_CorrectionRequest_StudentId").HasDatabaseName("IX_CorrectionRequest_StudentId");
        builder.HasIndex(new[] { "ResolvedBy" }, "IX_CorrectionRequest_ResolvedBy").HasDatabaseName("IX_CorrectionRequest_ResolvedBy");
        builder.HasOne<AttendanceRecord>().WithMany().HasForeignKey("RecordId").HasPrincipalKey("RecordId").HasConstraintName("FK_CorrectionRequest_RecordId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Student>().WithMany().HasForeignKey("StudentId").HasPrincipalKey("StudentId").HasConstraintName("FK_CorrectionRequest_StudentId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("ResolvedBy").HasPrincipalKey("UserId").HasConstraintName("FK_CorrectionRequest_ResolvedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
