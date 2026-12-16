using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Independent academic assignment history, including before placement. Exactly one current assignment per student.</summary>
public sealed class AcademicAssignment
{
    public Guid AssignmentId { get; set; }
    public Guid StudentId { get; set; }
    public Guid SupervisorId { get; set; }
    public Guid CollegeId { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedBy { get; set; }
}

internal sealed class AcademicAssignmentConfiguration : IEntityTypeConfiguration<AcademicAssignment>
{
    public void Configure(EntityTypeBuilder<AcademicAssignment> builder)
    {
        builder.ToTable("AcademicAssignment", "core", t =>
        {
            t.HasCheckConstraint("CK_AcademicAssignment_End", "([EndedAt] IS NULL AND [EndedBy] IS NULL) OR ([EndedAt] IS NOT NULL AND [EndedBy] IS NOT NULL AND [EndedAt]>=[AssignedAt])");
        });
        builder.HasKey("AssignmentId").HasName("PK_AcademicAssignment");
        builder.Property<Guid>("AssignmentId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("SupervisorId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CreatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("AssignedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("EndedAt").HasColumnType("datetime2(3)");
        builder.Property<Guid?>("EndedBy").HasColumnType("uniqueidentifier");
        builder.HasIndex(new[] { "StudentId" }, "UX_AcademicAssignment_Current").HasDatabaseName("UX_AcademicAssignment_Current").IsUnique().HasFilter("[EndedAt] IS NULL");
        builder.HasIndex(new[] { "StudentId", "CollegeId" }, "IX_AcademicAssignment_StudentId_CollegeId").HasDatabaseName("IX_AcademicAssignment_StudentId_CollegeId");
        builder.HasIndex(new[] { "SupervisorId", "CollegeId" }, "IX_AcademicAssignment_SupervisorId_CollegeId").HasDatabaseName("IX_AcademicAssignment_SupervisorId_CollegeId");
        builder.HasIndex(new[] { "CreatedBy" }, "IX_AcademicAssignment_CreatedBy").HasDatabaseName("IX_AcademicAssignment_CreatedBy");
        builder.HasIndex(new[] { "EndedBy" }, "IX_AcademicAssignment_EndedBy").HasDatabaseName("IX_AcademicAssignment_EndedBy");
        builder.HasOne<Student>().WithMany().HasForeignKey("StudentId", "CollegeId").HasPrincipalKey("StudentId", "CollegeId").HasConstraintName("FK_AcademicAssignment_StudentId_CollegeId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Supervisor>().WithMany().HasForeignKey("SupervisorId", "CollegeId").HasPrincipalKey("SupervisorId", "CollegeId").HasConstraintName("FK_AcademicAssignment_SupervisorId_CollegeId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CreatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_AcademicAssignment_CreatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("EndedBy").HasPrincipalKey("UserId").HasConstraintName("FK_AcademicAssignment_EndedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
