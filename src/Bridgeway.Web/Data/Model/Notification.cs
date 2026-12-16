using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Planned per-recipient notification with its delivery outcome. Queuing never proves an invitation or message was delivered; each attempt is also logged in History.</summary>
public sealed class Notification
{
    public Guid NotificationId { get; set; }
    public Guid RecipientId { get; set; }
    public string Channel { get; set; } = default!;
    public string TemplateKey { get; set; } = default!;
    public string Subject { get; set; } = default!;
    public string Body { get; set; } = default!;
    public string Status { get; set; } = "Pending";
    public string IdempotencyKey { get; set; } = default!;
    public int AttemptCount { get; set; } = 0;
    public DateTime? LastAttemptAt { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notification", "notifications", t =>
        {
            t.HasCheckConstraint("CK_Notification_Channel", "[Channel] IN (N'InApp', N'Email')");
            t.HasCheckConstraint("CK_Notification_Status", "[Status] IN (N'Pending', N'Attempted', N'Delivered', N'Failed', N'Cancelled')");
            t.HasCheckConstraint("CK_Notification_Attempts", "[AttemptCount]>=0 AND ([Status] NOT IN (N'Attempted',N'Delivered',N'Failed') OR ([AttemptCount]>0 AND [LastAttemptAt] IS NOT NULL))");
        });
        builder.HasKey("NotificationId").HasName("PK_Notification");
        builder.HasAlternateKey("RecipientId", "Channel", "IdempotencyKey").HasName("UQ_Notification_Idempotency");
        builder.Property<Guid>("NotificationId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("RecipientId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Channel").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("TemplateKey").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("Subject").HasColumnType("nvarchar(200)").IsRequired();
        builder.Property<string>("Body").HasColumnType("nvarchar(4000)").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Pending'");
        builder.Property<string>("IdempotencyKey").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<int>("AttemptCount").HasColumnType("int").IsRequired().HasDefaultValueSql("0");
        builder.Property<DateTime?>("LastAttemptAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("ProviderMessageId").HasColumnType("nvarchar(160)");
        builder.Property<string?>("FailureReason").HasColumnType("nvarchar(1000)");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("ReadAt").HasColumnType("datetime2(3)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("RecipientId").HasPrincipalKey("UserId").HasConstraintName("FK_Notification_RecipientId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
