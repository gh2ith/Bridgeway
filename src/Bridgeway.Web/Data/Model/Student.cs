using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>College-owned academic identity with the editable profile. Skills are a list on the profile; the current CV is a file reference.</summary>
public sealed class Student
{
    public Guid StudentId { get; set; }
    public Guid UserId { get; set; }
    public Guid CollegeId { get; set; }
    public string CollegeKind { get; set; } = "College";
    public string Role { get; set; } = "Student";
    public string StudentNumber { get; set; } = default!;
    public string Faculty { get; set; } = default!;
    public string Department { get; set; } = default!;
    public string StudyYear { get; set; } = default!;
    public decimal Gpa { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? DisplayName { get; set; }
    public string? ProfilePhone { get; set; }
    public string? Bio { get; set; }
    public string SkillsJson { get; set; } = "[]";
    public Guid? CvFileId { get; set; }
    public DateTime? ProfileUpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> builder)
    {
        builder.ToTable("Student", "core", t =>
        {
            t.HasCheckConstraint("CK_Student_CollegeKind", "[CollegeKind] IN (N'College')");
            t.HasCheckConstraint("CK_Student_Role", "[Role] IN (N'Student')");
            t.HasCheckConstraint("CK_Student_StudyYear", "[StudyYear] IN (N'1', N'2', N'3', N'4', N'5', N'6', N'Graduate')");
            t.HasCheckConstraint("CK_Student_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Student_Gpa", "[Gpa] BETWEEN 0 AND 4");
        });
        builder.HasKey("StudentId").HasName("PK_Student");
        builder.HasAlternateKey("UserId").HasName("UQ_Student_User");
        builder.HasAlternateKey("StudentId", "CollegeId").HasName("UQ_Student_Scope");
        builder.HasAlternateKey("CollegeId", "StudentNumber").HasName("UQ_Student_Number");
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("UserId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CollegeKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'College'");
        builder.Property<string>("Role").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'Student'");
        builder.Property<string>("StudentNumber").HasColumnType("nvarchar(40)").IsRequired();
        builder.Property<string>("Faculty").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("Department").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("StudyYear").HasColumnType("nvarchar(12)").IsRequired();
        builder.Property<decimal>("Gpa").HasColumnType("decimal(3,2)").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<string?>("DisplayName").HasColumnType("nvarchar(160)");
        builder.Property<string?>("ProfilePhone").HasColumnType("nvarchar(30)");
        builder.Property<string?>("Bio").HasColumnType("nvarchar(3000)");
        builder.Property<string>("SkillsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<Guid?>("CvFileId").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("ProfileUpdatedAt").HasColumnType("datetime2(3)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "UserId", "CollegeId", "Role" }, "IX_Student_UserId_CollegeId_Role").HasDatabaseName("IX_Student_UserId_CollegeId_Role");
        builder.HasIndex(new[] { "CollegeId", "CollegeKind" }, "IX_Student_CollegeId_CollegeKind").HasDatabaseName("IX_Student_CollegeId_CollegeKind");
        builder.HasIndex(new[] { "CvFileId" }, "IX_Student_CvFileId").HasDatabaseName("IX_Student_CvFileId");
        builder.HasOne<Organization>().WithMany().HasForeignKey("CollegeId", "CollegeKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_Student_CollegeId_CollegeKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<FileAsset>().WithMany().HasForeignKey("CvFileId").HasPrincipalKey("FileId").HasConstraintName("FK_Student_CvFileId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
