using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>One record per placement and Amman calendar date, with the codes used to check in and out and the latest correction. Missing rows mean Not recorded, never automatically absent. Earlier values are kept in History.</summary>
public sealed class AttendanceRecord
{
    public Guid RecordId { get; set; }
    public Guid PlacementId { get; set; }
    public DateOnly TrainingDate { get; set; }
    public string Status { get; set; } = default!;
    public DateTime? CheckInAt { get; set; }
    public DateTime? CheckOutAt { get; set; }
    public Guid? CheckInSessionId { get; set; }
    public string? CheckInAction { get; set; }
    public Guid? CheckOutSessionId { get; set; }
    public string? CheckOutAction { get; set; }
    public Guid? CorrectedBy { get; set; }
    public DateTime? CorrectedAt { get; set; }
    public string? CorrectionReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> builder)
    {
        builder.ToTable("AttendanceRecord", "attendance", t =>
        {
            t.HasCheckConstraint("CK_AttendanceRecord_Status", "[Status] IN (N'Present', N'Absent', N'Excused')");
            t.HasCheckConstraint("CK_AttendanceRecord_Times", "[CheckOutAt] IS NULL OR ([CheckInAt] IS NOT NULL AND [CheckOutAt]>=[CheckInAt])");
            t.HasCheckConstraint("CK_AttendanceRecord_CheckInCode", "([CheckInSessionId] IS NULL AND [CheckInAction] IS NULL) OR ([CheckInSessionId] IS NOT NULL AND [CheckInAction]=N'CheckIn')");
            t.HasCheckConstraint("CK_AttendanceRecord_CheckOutCode", "([CheckOutSessionId] IS NULL AND [CheckOutAction] IS NULL) OR ([CheckOutSessionId] IS NOT NULL AND [CheckOutAction]=N'CheckOut')");
            t.HasCheckConstraint("CK_AttendanceRecord_Correction", "([CorrectedAt] IS NULL AND [CorrectedBy] IS NULL AND [CorrectionReason] IS NULL) OR ([CorrectedAt] IS NOT NULL AND [CorrectedBy] IS NOT NULL AND NULLIF(LTRIM(RTRIM([CorrectionReason])),N'') IS NOT NULL)");
        });
        builder.HasKey("RecordId").HasName("PK_AttendanceRecord");
        builder.HasAlternateKey("PlacementId", "TrainingDate").HasName("UQ_AttendanceRecord_Day");
        builder.Property<Guid>("RecordId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("PlacementId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateOnly>("TrainingDate").HasColumnType("date").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<DateTime?>("CheckInAt").HasColumnType("datetime2(3)");
        builder.Property<DateTime?>("CheckOutAt").HasColumnType("datetime2(3)");
        builder.Property<Guid?>("CheckInSessionId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("CheckInAction").HasColumnType("nvarchar(16)");
        builder.Property<Guid?>("CheckOutSessionId").HasColumnType("uniqueidentifier");
        builder.Property<string?>("CheckOutAction").HasColumnType("nvarchar(16)");
        builder.Property<Guid?>("CorrectedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("CorrectedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("CorrectionReason").HasColumnType("nvarchar(1000)");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "CheckInSessionId", "PlacementId" }, "UX_AttendanceRecord_ScanIn").HasDatabaseName("UX_AttendanceRecord_ScanIn").IsUnique().HasFilter("[CheckInSessionId] IS NOT NULL");
        builder.HasIndex(new[] { "CheckOutSessionId", "PlacementId" }, "UX_AttendanceRecord_ScanOut").HasDatabaseName("UX_AttendanceRecord_ScanOut").IsUnique().HasFilter("[CheckOutSessionId] IS NOT NULL");
        builder.HasIndex(new[] { "CheckInSessionId", "CheckInAction" }, "IX_AttendanceRecord_CheckInSessionId_CheckInAction").HasDatabaseName("IX_AttendanceRecord_CheckInSessionId_CheckInAction");
        builder.HasIndex(new[] { "CheckOutSessionId", "CheckOutAction" }, "IX_AttendanceRecord_CheckOutSessionId_CheckOutAction").HasDatabaseName("IX_AttendanceRecord_CheckOutSessionId_CheckOutAction");
        builder.HasIndex(new[] { "CorrectedBy" }, "IX_AttendanceRecord_CorrectedBy").HasDatabaseName("IX_AttendanceRecord_CorrectedBy");
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_AttendanceRecord_PlacementId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<QrSession>().WithMany().HasForeignKey("CheckInSessionId", "CheckInAction").HasPrincipalKey("SessionId", "Action").HasConstraintName("FK_AttendanceRecord_CheckInSessionId_CheckInAction").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<QrSession>().WithMany().HasForeignKey("CheckOutSessionId", "CheckOutAction").HasPrincipalKey("SessionId", "Action").HasConstraintName("FK_AttendanceRecord_CheckOutSessionId_CheckOutAction").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CorrectedBy").HasPrincipalKey("UserId").HasConstraintName("FK_AttendanceRecord_CorrectedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
