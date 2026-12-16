using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Planned access to one course, granted by a verified paid order. Lesson progress is a list on the row and never contributes internship hours. Revocation is explicit.</summary>
public sealed class Enrollment
{
    public Guid EnrollmentId { get; set; }
    public Guid StudentId { get; set; }
    public Guid CourseId { get; set; }
    public Guid OrderId { get; set; }
    public int CourseRevision { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
    public string ProgressJson { get; set; } = "[]";
}

internal sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("Enrollment", "learning", t =>
        {
            t.HasCheckConstraint("CK_Enrollment_Status", "[Status] IN (N'Active', N'Revoked')");
            t.HasCheckConstraint("CK_Enrollment_ProgressJson", "ISJSON([ProgressJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Enrollment_Revocation", "([Status]=N'Active' AND [RevokedAt] IS NULL AND [RevocationReason] IS NULL) OR ([Status]=N'Revoked' AND [RevokedAt] IS NOT NULL AND NULLIF(LTRIM(RTRIM([RevocationReason])),N'') IS NOT NULL)");
        });
        builder.HasKey("EnrollmentId").HasName("PK_Enrollment");
        builder.HasAlternateKey("OrderId", "CourseId").HasName("UQ_Enrollment_OrderCourse");
        builder.Property<Guid>("EnrollmentId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CourseId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("OrderId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("CourseRevision").HasColumnType("int").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Active'");
        builder.Property<DateTime>("GrantedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("RevokedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("RevocationReason").HasColumnType("nvarchar(1000)");
        builder.Property<string>("ProgressJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.HasIndex(new[] { "StudentId", "CourseId" }, "UX_Enrollment_ActiveCourse").HasDatabaseName("UX_Enrollment_ActiveCourse").IsUnique().HasFilter("[Status]=N'Active'");
        builder.HasIndex(new[] { "StudentId" }, "IX_Enrollment_StudentId").HasDatabaseName("IX_Enrollment_StudentId");
        builder.HasIndex(new[] { "CourseId" }, "IX_Enrollment_CourseId").HasDatabaseName("IX_Enrollment_CourseId");
        builder.HasOne<Student>().WithMany().HasForeignKey("StudentId").HasPrincipalKey("StudentId").HasConstraintName("FK_Enrollment_StudentId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Course>().WithMany().HasForeignKey("CourseId").HasPrincipalKey("CourseId").HasConstraintName("FK_Enrollment_CourseId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey("OrderId").HasPrincipalKey("OrderId").HasConstraintName("FK_Enrollment_OrderId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
