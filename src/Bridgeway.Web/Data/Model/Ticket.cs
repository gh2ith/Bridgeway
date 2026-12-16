using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Routed support conversation. Unassigned student tickets wait for assignment while remaining In progress.</summary>
public sealed class Ticket
{
    public Guid TicketId { get; set; }
    public Guid RequesterId { get; set; }
    public string Subject { get; set; } = default!;
    public string Category { get; set; } = default!;
    public string Priority { get; set; } = "Normal";
    public string? Context { get; set; }
    public Guid? PlacementId { get; set; }
    public Guid? ListingId { get; set; }
    public Guid? WeekId { get; set; }
    public string RecipientRole { get; set; } = default!;
    public Guid? RecipientOrganizationId { get; set; }
    public Guid? RecipientSupervisorId { get; set; }
    public string Status { get; set; } = "In progress";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("Ticket", "support", t =>
        {
            t.HasCheckConstraint("CK_Ticket_Status", "[Status] IN (N'In progress', N'Awaiting requester', N'Resolved')");
            t.HasCheckConstraint("CK_Ticket_Priority", "[Priority] IN (N'Normal')");
            t.HasCheckConstraint("CK_Ticket_RecipientRole", "[RecipientRole] IN (N'PlatformAdmin', N'CollegeAdmin', N'Supervisor')");
            t.HasCheckConstraint("CK_Ticket_Resolution", "([Status]=N'Resolved' AND [ResolvedAt] IS NOT NULL) OR ([Status]<>N'Resolved' AND [ResolvedAt] IS NULL)");
        });
        builder.HasKey("TicketId").HasName("PK_Ticket");
        builder.Property<Guid>("TicketId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("RequesterId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Subject").HasColumnType("nvarchar(120)").IsRequired();
        builder.Property<string>("Category").HasColumnType("nvarchar(40)").IsRequired();
        builder.Property<string>("Priority").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Normal'");
        builder.Property<string?>("Context").HasColumnType("nvarchar(180)");
        builder.Property<Guid?>("PlacementId").HasColumnType("uniqueidentifier");
        builder.Property<Guid?>("ListingId").HasColumnType("uniqueidentifier");
        builder.Property<Guid?>("WeekId").HasColumnType("uniqueidentifier");
        builder.Property<string>("RecipientRole").HasColumnType("nvarchar(20)").IsRequired();
        builder.Property<Guid?>("RecipientOrganizationId").HasColumnType("uniqueidentifier");
        builder.Property<Guid?>("RecipientSupervisorId").HasColumnType("uniqueidentifier");
        builder.Property<string>("Status").HasColumnType("nvarchar(24)").IsRequired().HasDefaultValueSql("N'In progress'");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("ResolvedAt").HasColumnType("datetime2(3)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "RequesterId" }, "IX_Ticket_RequesterId").HasDatabaseName("IX_Ticket_RequesterId");
        builder.HasIndex(new[] { "RecipientOrganizationId" }, "IX_Ticket_RecipientOrganizationId").HasDatabaseName("IX_Ticket_RecipientOrganizationId");
        builder.HasIndex(new[] { "RecipientSupervisorId" }, "IX_Ticket_RecipientSupervisorId").HasDatabaseName("IX_Ticket_RecipientSupervisorId");
        builder.HasIndex(new[] { "PlacementId" }, "IX_Ticket_PlacementId").HasDatabaseName("IX_Ticket_PlacementId");
        builder.HasIndex(new[] { "ListingId" }, "IX_Ticket_ListingId").HasDatabaseName("IX_Ticket_ListingId");
        builder.HasIndex(new[] { "WeekId" }, "IX_Ticket_WeekId").HasDatabaseName("IX_Ticket_WeekId");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("RequesterId").HasPrincipalKey("UserId").HasConstraintName("FK_Ticket_RequesterId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Organization>().WithMany().HasForeignKey("RecipientOrganizationId").HasPrincipalKey("OrganizationId").HasConstraintName("FK_Ticket_RecipientOrganizationId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Supervisor>().WithMany().HasForeignKey("RecipientSupervisorId").HasPrincipalKey("SupervisorId").HasConstraintName("FK_Ticket_RecipientSupervisorId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_Ticket_PlacementId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Listing>().WithMany().HasForeignKey("ListingId").HasPrincipalKey("ListingId").HasConstraintName("FK_Ticket_ListingId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<PlacementWeek>().WithMany().HasForeignKey("WeekId").HasPrincipalKey("WeekId").HasConstraintName("FK_Ticket_WeekId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
