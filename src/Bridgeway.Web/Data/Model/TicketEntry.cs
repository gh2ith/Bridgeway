using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>An ordered requester or handler message, routing change, or resolution in a ticket conversation.</summary>
public sealed class TicketEntry
{
    public Guid EntryId { get; set; }
    public long EntryNumber { get; set; }
    public Guid TicketId { get; set; }
    public Guid ActorId { get; set; }
    public string Kind { get; set; } = default!;
    public string? Body { get; set; }
    public string Action { get; set; } = default!;
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = default!;
    public Guid? RecipientSupervisorId { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class TicketEntryConfiguration : IEntityTypeConfiguration<TicketEntry>
{
    public void Configure(EntityTypeBuilder<TicketEntry> builder)
    {
        builder.ToTable("TicketEntry", "support", t =>
        {
            t.HasCheckConstraint("CK_TicketEntry_Kind", "[Kind] IN (N'Message', N'Routing', N'Status')");
            t.HasCheckConstraint("CK_TicketEntry_FromStatus", "[FromStatus] IN (N'In progress', N'Awaiting requester', N'Resolved')");
            t.HasCheckConstraint("CK_TicketEntry_ToStatus", "[ToStatus] IN (N'In progress', N'Awaiting requester', N'Resolved')");
            t.HasCheckConstraint("CK_TicketEntry_Content", "([Kind]=N'Message' AND [Body] IS NOT NULL AND LEN(TRIM([Body]))>0) OR ([Kind] IN (N'Routing',N'Status') AND [Body] IS NULL)");
            t.HasCheckConstraint("CK_TicketEntry_Action", "LEN(TRIM([Action]))>0");
        });
        builder.HasKey("EntryId").HasName("PK_TicketEntry");
        builder.Property<Guid>("EntryId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<long>("EntryNumber").HasColumnType("bigint").IsRequired().ValueGeneratedOnAdd().UseIdentityColumn();
        builder.Property<Guid>("TicketId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("ActorId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string?>("Body").HasColumnType("nvarchar(3000)");
        builder.Property<string>("Action").HasColumnType("nvarchar(32)").IsRequired();
        builder.Property<string?>("FromStatus").HasColumnType("nvarchar(24)");
        builder.Property<string>("ToStatus").HasColumnType("nvarchar(24)").IsRequired();
        builder.Property<Guid?>("RecipientSupervisorId").HasColumnType("uniqueidentifier");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.HasIndex(new[] { "TicketId", "EntryNumber" }, "IX_TicketEntry_Conversation").HasDatabaseName("IX_TicketEntry_Conversation");
        builder.HasIndex(new[] { "ActorId" }, "IX_TicketEntry_ActorId").HasDatabaseName("IX_TicketEntry_ActorId");
        builder.HasIndex(new[] { "RecipientSupervisorId" }, "IX_TicketEntry_RecipientSupervisorId").HasDatabaseName("IX_TicketEntry_RecipientSupervisorId");
        builder.HasOne<Ticket>().WithMany().HasForeignKey("TicketId").HasPrincipalKey("TicketId").HasConstraintName("FK_TicketEntry_TicketId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("ActorId").HasPrincipalKey("UserId").HasConstraintName("FK_TicketEntry_ActorId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Supervisor>().WithMany().HasForeignKey("RecipientSupervisorId").HasPrincipalKey("SupervisorId").HasConstraintName("FK_TicketEntry_RecipientSupervisorId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
