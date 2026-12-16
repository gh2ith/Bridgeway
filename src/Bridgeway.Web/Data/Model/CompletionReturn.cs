using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>
/// A completion review sent back one step with a reason: the academic supervisor returns the company evaluation to the
/// company, or the college administrator returns the academic assessment to the supervisor. At most one is open per
/// placement; it is resolved when the receiving side sends its revised version (or, for a supervisor, sends it back to the company).
/// </summary>
public sealed class CompletionReturn
{
    public Guid ReturnId { get; set; }
    public Guid PlacementId { get; set; }
    public string FromRole { get; set; } = default!;
    public string ToRole { get; set; } = default!;
    public string Reason { get; set; } = default!;
    public Guid ReturnedBy { get; set; }
    public DateTime ReturnedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
}

internal sealed class CompletionReturnConfiguration : IEntityTypeConfiguration<CompletionReturn>
{
    public void Configure(EntityTypeBuilder<CompletionReturn> builder)
    {
        builder.ToTable("CompletionReturn", "training", t =>
            t.HasCheckConstraint("CK_CompletionReturn_Route", "([FromRole]=N'Supervisor' AND [ToRole]=N'Company') OR ([FromRole]=N'College' AND [ToRole]=N'Supervisor')"));
        builder.HasKey(r => r.ReturnId).HasName("PK_CompletionReturn");
        builder.Property(r => r.ReturnId).HasColumnType("uniqueidentifier").HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(r => r.PlacementId).HasColumnType("uniqueidentifier").IsRequired();
        builder.Property(r => r.FromRole).HasColumnType("nvarchar(16)").IsRequired();
        builder.Property(r => r.ToRole).HasColumnType("nvarchar(16)").IsRequired();
        builder.Property(r => r.Reason).HasColumnType("nvarchar(1000)").IsRequired();
        builder.Property(r => r.ReturnedBy).HasColumnType("uniqueidentifier").IsRequired();
        builder.Property(r => r.ReturnedAt).HasColumnType("datetime2(3)").IsRequired();
        builder.Property(r => r.ResolvedAt).HasColumnType("datetime2(3)");
        // Only one return can be open for a placement at a time.
        builder.HasIndex(r => r.PlacementId).HasDatabaseName("UX_CompletionReturn_Open").IsUnique().HasFilter("[ResolvedAt] IS NULL");
        builder.HasIndex(r => new { r.PlacementId, r.ReturnedAt }).HasDatabaseName("IX_CompletionReturn_Placement");
        builder.HasOne<Placement>().WithMany().HasForeignKey(r => r.PlacementId).HasPrincipalKey("PlacementId").HasConstraintName("FK_CompletionReturn_PlacementId").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(r => r.ReturnedBy).HasPrincipalKey("UserId").HasConstraintName("FK_CompletionReturn_ReturnedBy").OnDelete(DeleteBehavior.NoAction);
    }
}
