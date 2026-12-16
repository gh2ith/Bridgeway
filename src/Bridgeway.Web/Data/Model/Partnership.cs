using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>College-company connection, created by Platform Admin. Without a row the two are not linked and the college's students do not see the company's listings. Inactive displays as Paused. Pause and resume history is kept in History.</summary>
public sealed class Partnership
{
    public Guid PartnershipId { get; set; }
    public Guid CollegeId { get; set; }
    public string CollegeKind { get; set; } = "College";
    public Guid CompanyId { get; set; }
    public string CompanyKind { get; set; } = "Company";
    public string Status { get; set; } = "Active";
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class PartnershipConfiguration : IEntityTypeConfiguration<Partnership>
{
    public void Configure(EntityTypeBuilder<Partnership> builder)
    {
        builder.ToTable("Partnership", "core", t =>
        {
            t.HasCheckConstraint("CK_Partnership_Status", "[Status] IN (N'Active', N'Inactive')");
            t.HasCheckConstraint("CK_Partnership_CollegeKind", "[CollegeKind] IN (N'College')");
            t.HasCheckConstraint("CK_Partnership_CompanyKind", "[CompanyKind] IN (N'Company')");
        });
        builder.HasKey("PartnershipId").HasName("PK_Partnership");
        builder.HasAlternateKey("CollegeId", "CompanyId").HasName("UQ_Partnership_Pair");
        builder.Property<Guid>("PartnershipId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CollegeKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'College'");
        builder.Property<Guid>("CompanyId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CompanyKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Company'");
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Active'");
        builder.Property<Guid>("CreatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "CollegeId", "CollegeKind" }, "IX_Partnership_CollegeId_CollegeKind").HasDatabaseName("IX_Partnership_CollegeId_CollegeKind");
        builder.HasIndex(new[] { "CompanyId", "CompanyKind" }, "IX_Partnership_CompanyId_CompanyKind").HasDatabaseName("IX_Partnership_CompanyId_CompanyKind");
        builder.HasIndex(new[] { "CreatedBy" }, "IX_Partnership_CreatedBy").HasDatabaseName("IX_Partnership_CreatedBy");
        builder.HasOne<Organization>().WithMany().HasForeignKey("CollegeId", "CollegeKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_Partnership_CollegeId_CollegeKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Organization>().WithMany().HasForeignKey("CompanyId", "CompanyKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_Partnership_CompanyId_CompanyKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CreatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Partnership_CreatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
