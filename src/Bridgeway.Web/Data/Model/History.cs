using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>One append-only log of who did what and when, replacing the separate event and revision tables. Details hold the before and after values. EntityId is descriptive context, not a foreign key.</summary>
public sealed class History
{
    public Guid HistoryId { get; set; }
    public long HistoryNumber { get; set; }
    public Guid? ActorId { get; set; }
    public string EntityType { get; set; } = default!;
    public Guid EntityId { get; set; }
    public string Action { get; set; } = default!;
    public string? Reason { get; set; }
    public string DetailsJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
}

internal sealed class HistoryConfiguration : IEntityTypeConfiguration<History>
{
    public void Configure(EntityTypeBuilder<History> builder)
    {
        builder.ToTable("History", "core", t =>
        {
            t.HasCheckConstraint("CK_History_EntityType", "[EntityType] IN (N'Account', N'Assignment', N'Partnership', N'Listing', N'Application', N'Placement', N'Week', N'Task', N'Report', N'Evaluation', N'Attendance', N'Meeting', N'Order', N'Notification')");
            t.HasCheckConstraint("CK_History_DetailsJson", "ISJSON([DetailsJson], OBJECT)=1");
            t.HasCheckConstraint("CK_History_Action", "LEN(TRIM([Action]))>0");
            t.HasTrigger("TR_History_AppendOnly");
        });
        builder.HasKey("HistoryId").HasName("PK_History");
        builder.Property<Guid>("HistoryId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<long>("HistoryNumber").HasColumnType("bigint").IsRequired().ValueGeneratedOnAdd().UseIdentityColumn();
        builder.Property<Guid?>("ActorId").HasColumnType("uniqueidentifier");
        builder.Property<string>("EntityType").HasColumnType("nvarchar(24)").IsRequired();
        builder.Property<Guid>("EntityId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Action").HasColumnType("nvarchar(48)").IsRequired();
        builder.Property<string?>("Reason").HasColumnType("nvarchar(1000)");
        builder.Property<string>("DetailsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'{}'");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.HasIndex(new[] { "EntityType", "EntityId", "HistoryNumber" }, "IX_History_Entity").HasDatabaseName("IX_History_Entity");
        builder.HasIndex(new[] { "ActorId" }, "IX_History_ActorId").HasDatabaseName("IX_History_ActorId");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("ActorId").HasPrincipalKey("UserId").HasConstraintName("FK_History_ActorId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
