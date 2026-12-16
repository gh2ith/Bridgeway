using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Fixed weekly agreement, the editable weekly plan and one supervisor-verified credit. A previous week with any report submission unlocks the next week permanently.</summary>
public sealed class PlacementWeek
{
    public Guid WeekId { get; set; }
    public Guid PlacementId { get; set; }
    public int WeekNumber { get; set; }
    public string AgreedTitle { get; set; } = default!;
    public int AllocatedHours { get; set; }
    public string WorkTitle { get; set; } = default!;
    public string ObjectivesJson { get; set; } = "[]";
    public string Status { get; set; } = "Draft";
    public int PlanRevision { get; set; }
    public byte[] RowVersion { get; set; } = default!;
    public Guid? VerifiedReportId { get; set; }
    public int? VerifiedHours { get; set; }
    public DateTime? VerifiedAt { get; set; }
}

internal sealed class PlacementWeekConfiguration : IEntityTypeConfiguration<PlacementWeek>
{
    public void Configure(EntityTypeBuilder<PlacementWeek> builder)
    {
        builder.ToTable("PlacementWeek", "training", t =>
        {
            t.HasCheckConstraint("CK_PlacementWeek_Status", "[Status] IN (N'Draft', N'Submitted', N'Revision', N'Verified')");
            t.HasCheckConstraint("CK_PlacementWeek_ObjectivesJson", "ISJSON([ObjectivesJson], ARRAY)=1");
            t.HasCheckConstraint("CK_PlacementWeek_Allocation", "[WeekNumber] BETWEEN 1 AND 52 AND [AllocatedHours] BETWEEN 1 AND 168 AND [PlanRevision]>0");
            t.HasCheckConstraint("CK_PlacementWeek_Verification", "([Status]<>N'Verified' AND [VerifiedReportId] IS NULL AND [VerifiedAt] IS NULL AND [VerifiedHours] IS NULL) OR ([Status]=N'Verified' AND [VerifiedReportId] IS NOT NULL AND [VerifiedAt] IS NOT NULL AND [VerifiedHours] IS NOT NULL AND [VerifiedHours]=[AllocatedHours])");
        });
        builder.HasKey("WeekId").HasName("PK_PlacementWeek");
        builder.HasAlternateKey("PlacementId", "WeekNumber").HasName("UQ_PlacementWeek_Ordinal");
        builder.HasAlternateKey("WeekId", "AllocatedHours").HasName("UQ_PlacementWeek_AgreedAllocation");
        builder.Property<Guid>("WeekId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("PlacementId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("WeekNumber").HasColumnType("int").IsRequired();
        builder.Property<string>("AgreedTitle").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<int>("AllocatedHours").HasColumnType("int").IsRequired();
        builder.Property<string>("WorkTitle").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("ObjectivesJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("Status").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'Draft'");
        builder.Property<int>("PlanRevision").HasColumnType("int").IsRequired();
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.Property<Guid?>("VerifiedReportId").HasColumnType("uniqueidentifier");
        builder.Property<int?>("VerifiedHours").HasColumnType("int");
        builder.Property<DateTime?>("VerifiedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "VerifiedReportId" }, "UX_PlacementWeek_VerifiedReport").HasDatabaseName("UX_PlacementWeek_VerifiedReport").IsUnique().HasFilter("[VerifiedReportId] IS NOT NULL");
        builder.HasIndex(new[] { "VerifiedReportId", "WeekId", "AllocatedHours", "Status" }, "IX_PlacementWeek_VerifiedReportId_WeekId_AllocatedHours_Status").HasDatabaseName("IX_PlacementWeek_VerifiedReportId_WeekId_AllocatedHours_Status");
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_PlacementWeek_PlacementId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
