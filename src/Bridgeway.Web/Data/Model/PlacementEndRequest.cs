using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>
/// A student's or host company's request to end an active placement early. The college administrator decides; the assigned
/// academic supervisor may add a note but does not decide. At most one request per placement is open at a time, and decided
/// or cancelled requests stay on record.
/// </summary>
public sealed class PlacementEndRequest
{
    public Guid RequestId { get; set; }
    public Guid PlacementId { get; set; }
    public Guid RequestedBy { get; set; }
    public string RequesterRole { get; set; } = default!;
    public string EndType { get; set; } = default!;
    public string Reason { get; set; } = default!;
    public string Status { get; set; } = "Open";
    public DateTime CreatedAt { get; set; }
    public string? SupervisorNote { get; set; }
    public Guid? SupervisorNoteBy { get; set; }
    public DateTime? SupervisorNoteAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class PlacementEndRequestConfiguration : IEntityTypeConfiguration<PlacementEndRequest>
{
    public void Configure(EntityTypeBuilder<PlacementEndRequest> builder)
    {
        builder.ToTable("PlacementEndRequest", "training", t =>
        {
            t.HasCheckConstraint("CK_PlacementEndRequest_Status", "[Status] IN (N'Open', N'Approved', N'Declined', N'Cancelled')");
            t.HasCheckConstraint("CK_PlacementEndRequest_Requester", "([RequesterRole]=N'Student' AND [EndType] IN (N'Withdrawal', N'Transfer')) OR ([RequesterRole]=N'CompanyAdmin' AND [EndType] IN (N'Termination', N'Transfer'))");
            t.HasCheckConstraint("CK_PlacementEndRequest_Reason", "NULLIF(LTRIM(RTRIM([Reason])),N'') IS NOT NULL");
            t.HasCheckConstraint("CK_PlacementEndRequest_Decision", "([Status]=N'Open' AND [DecidedBy] IS NULL AND [DecidedAt] IS NULL) OR ([Status]<>N'Open' AND [DecidedBy] IS NOT NULL AND [DecidedAt] IS NOT NULL)");
            t.HasCheckConstraint("CK_PlacementEndRequest_Note", "([SupervisorNote] IS NULL AND [SupervisorNoteBy] IS NULL AND [SupervisorNoteAt] IS NULL) OR ([SupervisorNote] IS NOT NULL AND [SupervisorNoteBy] IS NOT NULL AND [SupervisorNoteAt] IS NOT NULL)");
        });
        builder.HasKey("RequestId").HasName("PK_PlacementEndRequest");
        builder.Property<Guid>("RequestId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("PlacementId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("RequestedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("RequesterRole").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("EndType").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("Reason").HasColumnType("nvarchar(1500)").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Open'");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<string?>("SupervisorNote").HasColumnType("nvarchar(1500)");
        builder.Property<Guid?>("SupervisorNoteBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("SupervisorNoteAt").HasColumnType("datetime2(3)");
        builder.Property<Guid?>("DecidedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("DecidedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("DecisionNote").HasColumnType("nvarchar(1500)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "PlacementId" }, "UX_PlacementEndRequest_Open").HasDatabaseName("UX_PlacementEndRequest_Open").IsUnique().HasFilter("[Status]=N'Open'");
        builder.HasIndex(new[] { "PlacementId" }, "IX_PlacementEndRequest_PlacementId").HasDatabaseName("IX_PlacementEndRequest_PlacementId");
        builder.HasIndex(new[] { "RequestedBy" }, "IX_PlacementEndRequest_RequestedBy").HasDatabaseName("IX_PlacementEndRequest_RequestedBy");
        builder.HasIndex(new[] { "SupervisorNoteBy" }, "IX_PlacementEndRequest_SupervisorNoteBy").HasDatabaseName("IX_PlacementEndRequest_SupervisorNoteBy");
        builder.HasIndex(new[] { "DecidedBy" }, "IX_PlacementEndRequest_DecidedBy").HasDatabaseName("IX_PlacementEndRequest_DecidedBy");
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_PlacementEndRequest_PlacementId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("RequestedBy").HasPrincipalKey("UserId").HasConstraintName("FK_PlacementEndRequest_RequestedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("SupervisorNoteBy").HasPrincipalKey("UserId").HasConstraintName("FK_PlacementEndRequest_SupervisorNoteBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("DecidedBy").HasPrincipalKey("UserId").HasConstraintName("FK_PlacementEndRequest_DecidedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
