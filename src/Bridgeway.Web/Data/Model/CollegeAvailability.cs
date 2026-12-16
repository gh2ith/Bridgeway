using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>College-local listing discovery restriction. Existing applications and placements do not change.</summary>
public sealed class CollegeAvailability
{
    public Guid CollegeId { get; set; }
    public string CollegeKind { get; set; } = "College";
    public Guid ListingId { get; set; }
    public bool IsPaused { get; set; } = false;
    public Guid UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class CollegeAvailabilityConfiguration : IEntityTypeConfiguration<CollegeAvailability>
{
    public void Configure(EntityTypeBuilder<CollegeAvailability> builder)
    {
        builder.ToTable("CollegeAvailability", "recruitment", t =>
        {
            t.HasCheckConstraint("CK_CollegeAvailability_CollegeKind", "[CollegeKind] IN (N'College')");
        });
        builder.HasKey("CollegeId", "ListingId").HasName("PK_CollegeAvailability");
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CollegeKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'College'");
        builder.Property<Guid>("ListingId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<bool>("IsPaused").HasColumnType("bit").IsRequired().HasDefaultValueSql("0").ValueGeneratedNever();
        builder.Property<Guid>("UpdatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "CollegeId", "CollegeKind" }, "IX_CollegeAvailability_CollegeId_CollegeKind").HasDatabaseName("IX_CollegeAvailability_CollegeId_CollegeKind");
        builder.HasIndex(new[] { "ListingId" }, "IX_CollegeAvailability_ListingId").HasDatabaseName("IX_CollegeAvailability_ListingId");
        builder.HasIndex(new[] { "UpdatedBy" }, "IX_CollegeAvailability_UpdatedBy").HasDatabaseName("IX_CollegeAvailability_UpdatedBy");
        builder.HasOne<Organization>().WithMany().HasForeignKey("CollegeId", "CollegeKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_CollegeAvailability_CollegeId_CollegeKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Listing>().WithMany().HasForeignKey("ListingId").HasPrincipalKey("ListingId").HasConstraintName("FK_CollegeAvailability_ListingId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("UpdatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_CollegeAvailability_UpdatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
