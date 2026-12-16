using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>
/// A college a company chose for one of its listings. The company picks from its active partner colleges. The listing is
/// offered only to these colleges, and only while the college's partnership with the company is active. A college's own
/// pause (CollegeAvailability) still applies on top. Existing applications and placements keep their own copies.
/// </summary>
public sealed class ListingCollege
{
    public Guid ListingId { get; set; }
    public Guid CollegeId { get; set; }
    public string CollegeKind { get; set; } = "College";
    public Guid AddedBy { get; set; }
    public DateTime AddedAt { get; set; }
}

internal sealed class ListingCollegeConfiguration : IEntityTypeConfiguration<ListingCollege>
{
    public void Configure(EntityTypeBuilder<ListingCollege> builder)
    {
        builder.ToTable("ListingCollege", "recruitment", t =>
        {
            t.HasCheckConstraint("CK_ListingCollege_CollegeKind", "[CollegeKind] IN (N'College')");
        });
        builder.HasKey("ListingId", "CollegeId").HasName("PK_ListingCollege");
        builder.Property<Guid>("ListingId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CollegeKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'College'");
        builder.Property<Guid>("AddedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("AddedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.HasIndex(new[] { "CollegeId", "CollegeKind" }, "IX_ListingCollege_CollegeId_CollegeKind").HasDatabaseName("IX_ListingCollege_CollegeId_CollegeKind");
        builder.HasIndex(new[] { "AddedBy" }, "IX_ListingCollege_AddedBy").HasDatabaseName("IX_ListingCollege_AddedBy");
        builder.HasOne<Listing>().WithMany().HasForeignKey("ListingId").HasPrincipalKey("ListingId").HasConstraintName("FK_ListingCollege_ListingId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Organization>().WithMany().HasForeignKey("CollegeId", "CollegeKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_ListingCollege_CollegeId_CollegeKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("AddedBy").HasPrincipalKey("UserId").HasConstraintName("FK_ListingCollege_AddedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
