using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Planned course or bundle offer with its lessons and price. A bundle lists the courses it includes. No subscriptions are assumed.</summary>
public sealed class Course
{
    public Guid CourseId { get; set; }
    public string Slug { get; set; } = default!;
    public string Kind { get; set; } = "Course";
    public string Title { get; set; } = default!;
    public string Category { get; set; } = default!;
    public string Description { get; set; } = default!;
    public decimal Price { get; set; }
    public string Currency { get; set; } = default!;
    public string Status { get; set; } = "Draft";
    public string LessonsJson { get; set; } = "[]";
    public string IncludedCoursesJson { get; set; } = "[]";
    public int ContentRevision { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> builder)
    {
        builder.ToTable("Course", "learning", t =>
        {
            t.HasCheckConstraint("CK_Course_Kind", "[Kind] IN (N'Course', N'Bundle')");
            t.HasCheckConstraint("CK_Course_Status", "[Status] IN (N'Draft', N'Published', N'Retired')");
            t.HasCheckConstraint("CK_Course_LessonsJson", "ISJSON([LessonsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Course_IncludedCoursesJson", "ISJSON([IncludedCoursesJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Course_Price", "[Price]>=0 AND [ContentRevision]>0");
            t.HasCheckConstraint("CK_Course_Bundle", "([Kind]=N'Course' AND [IncludedCoursesJson]=N'[]') OR ([Kind]=N'Bundle' AND JSON_PATH_EXISTS([IncludedCoursesJson], '$[0]')=1)");
        });
        builder.HasKey("CourseId").HasName("PK_Course");
        builder.HasAlternateKey("Slug").HasName("UQ_Course_Slug");
        builder.Property<Guid>("CourseId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<string>("Slug").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Course'");
        builder.Property<string>("Title").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("Category").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("Description").HasColumnType("nvarchar(4000)").IsRequired();
        builder.Property<decimal>("Price").HasColumnType("decimal(19,4)").IsRequired();
        builder.Property<string>("Currency").HasColumnType("char(3)").IsRequired();
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Draft'");
        builder.Property<string>("LessonsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("IncludedCoursesJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<int>("ContentRevision").HasColumnType("int").IsRequired().HasDefaultValueSql("1");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
    }
}
