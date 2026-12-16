using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Opaque attendance session. Individual codes bind to a placement; shared codes bind to a company and training date.</summary>
public sealed class QrSession
{
    public Guid SessionId { get; set; }
    public Guid CompanyId { get; set; }
    public string CompanyKind { get; set; } = "Company";
    public Guid? PlacementId { get; set; }
    public string Kind { get; set; } = default!;
    public string Action { get; set; } = default!;
    public DateOnly TrainingDate { get; set; }
    public byte[] TokenHash { get; set; } = default!;
    public DateTime IssuedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string Status { get; set; } = "Open";
    public Guid IssuedBy { get; set; }
}

internal sealed class QrSessionConfiguration : IEntityTypeConfiguration<QrSession>
{
    public void Configure(EntityTypeBuilder<QrSession> builder)
    {
        builder.ToTable("QrSession", "attendance", t =>
        {
            t.HasCheckConstraint("CK_QrSession_CompanyKind", "[CompanyKind] IN (N'Company')");
            t.HasCheckConstraint("CK_QrSession_Kind", "[Kind] IN (N'Individual', N'Shared')");
            t.HasCheckConstraint("CK_QrSession_Action", "[Action] IN (N'CheckIn', N'CheckOut')");
            t.HasCheckConstraint("CK_QrSession_Status", "[Status] IN (N'Open', N'Consumed', N'Closed', N'Replaced')");
            t.HasCheckConstraint("CK_QrSession_Expiry", "DATEDIFF_BIG(millisecond,[IssuedAt],[ExpiresAt])=120000");
            t.HasCheckConstraint("CK_QrSession_Binding", "([Kind]=N'Individual' AND [PlacementId] IS NOT NULL) OR ([Kind]=N'Shared' AND [PlacementId] IS NULL)");
        });
        builder.HasKey("SessionId").HasName("PK_QrSession");
        builder.HasAlternateKey("TokenHash").HasName("UQ_QrSession_TokenHash");
        builder.HasAlternateKey("SessionId", "Action").HasName("UQ_QrSession_Action");
        builder.Property<Guid>("SessionId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("CompanyId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CompanyKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Company'");
        builder.Property<Guid?>("PlacementId").HasColumnType("uniqueidentifier");
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("Action").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<DateOnly>("TrainingDate").HasColumnType("date").IsRequired();
        builder.Property<byte[]>("TokenHash").HasColumnType("binary(32)").IsRequired();
        builder.Property<DateTime>("IssuedAt").HasColumnType("datetime2(3)").IsRequired();
        builder.Property<DateTime>("ExpiresAt").HasColumnType("datetime2(3)").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Open'");
        builder.Property<Guid>("IssuedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.HasIndex(new[] { "CompanyId", "CompanyKind" }, "IX_QrSession_CompanyId_CompanyKind").HasDatabaseName("IX_QrSession_CompanyId_CompanyKind");
        builder.HasIndex(new[] { "PlacementId" }, "IX_QrSession_PlacementId").HasDatabaseName("IX_QrSession_PlacementId");
        builder.HasIndex(new[] { "IssuedBy" }, "IX_QrSession_IssuedBy").HasDatabaseName("IX_QrSession_IssuedBy");
        builder.HasOne<Organization>().WithMany().HasForeignKey("CompanyId", "CompanyKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_QrSession_CompanyId_CompanyKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Placement>().WithMany().HasForeignKey("PlacementId").HasPrincipalKey("PlacementId").HasConstraintName("FK_QrSession_PlacementId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("IssuedBy").HasPrincipalKey("UserId").HasConstraintName("FK_QrSession_IssuedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
