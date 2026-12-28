using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Submitted application with its own copy of the profile, college requirements, schedule, questions and answers. Later edits never rewrite it.</summary>
public sealed class Application
{
    public Guid ApplicationId { get; set; }
    public Guid StudentId { get; set; }
    public Guid CollegeId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid ListingId { get; set; }
    public int ListingRevision { get; set; }
    public string ListingTitle { get; set; } = default!;
    public int RequiredHours { get; set; }
    public int MinimumWeeks { get; set; }
    public int? MaximumWeeklyHours { get; set; }
    public Guid? CvFileId { get; set; }
    public string ProfileName { get; set; } = default!;
    public string? ProfilePhone { get; set; }
    public string? ProfileBio { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime SubmittedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTime? CompanyAcceptedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ClosedReason { get; set; }
    public byte[] RowVersion { get; set; } = default!;
    public string AnswersJson { get; set; } = "[]";
    public string SkillsJson { get; set; } = "[]";
    public string ScheduleJson { get; set; } = default!;
}

internal sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.ToTable("Application", "recruitment", t =>
        {
            t.HasCheckConstraint("CK_Application_Status", "[Status] IN (N'Pending', N'Offered', N'Declined', N'Accepted', N'Placed', N'Rejected', N'Withdrawn', N'Closed')");
            t.HasCheckConstraint("CK_Application_AnswersJson", "ISJSON([AnswersJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Application_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Application_ScheduleJson", "ISJSON([ScheduleJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Application_SchedulePresent", "JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");
            t.HasCheckConstraint("CK_Application_Requirements", "[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168) AND [ListingRevision]>0");
        });
        builder.HasKey("ApplicationId").HasName("PK_Application");
        builder.HasAlternateKey("ApplicationId", "StudentId", "CollegeId", "CompanyId").HasName("UQ_Application_PlacementScope");
        builder.Property<Guid>("ApplicationId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("StudentId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CollegeId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("CompanyId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<Guid>("ListingId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<int>("ListingRevision").HasColumnType("int").IsRequired();
        builder.Property<string>("ListingTitle").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<int>("RequiredHours").HasColumnType("int").IsRequired();
        builder.Property<int>("MinimumWeeks").HasColumnType("int").IsRequired();
        builder.Property<int?>("MaximumWeeklyHours").HasColumnType("int");
        builder.Property<Guid?>("CvFileId").HasColumnType("uniqueidentifier");
        builder.Property<string>("ProfileName").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string?>("ProfilePhone").HasColumnType("nvarchar(30)");
        builder.Property<string?>("ProfileBio").HasColumnType("nvarchar(3000)");
        builder.Property<string>("Status").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'Pending'");
        builder.Property<DateTime>("SubmittedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<Guid?>("DecidedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("CompanyAcceptedAt").HasColumnType("datetime2(3)");
        builder.Property<DateTime?>("ClosedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("ClosedReason").HasColumnType("nvarchar(1000)");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.Property<string>("AnswersJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("SkillsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("ScheduleJson").HasColumnType("nvarchar(max)").IsRequired();
        builder.HasIndex(new[] { "StudentId", "ListingId" }, "UX_Application_NonWithdrawn").HasDatabaseName("UX_Application_NonWithdrawn").IsUnique().HasFilter("[Status]<>N'Withdrawn'");
        builder.HasIndex(new[] { "StudentId" }, "UX_Application_AcceptedOffer").HasDatabaseName("UX_Application_AcceptedOffer").IsUnique().HasFilter("[Status]=N'Accepted'");
        builder.HasIndex(new[] { "CompanyId", "Status", "SubmittedAt" }, "IX_Application_CompanyQueue").HasDatabaseName("IX_Application_CompanyQueue");
        builder.HasIndex(new[] { "StudentId", "CollegeId" }, "IX_Application_StudentId_CollegeId").HasDatabaseName("IX_Application_StudentId_CollegeId");
        builder.HasIndex(new[] { "ListingId", "CompanyId" }, "IX_Application_ListingId_CompanyId").HasDatabaseName("IX_Application_ListingId_CompanyId");
        builder.HasIndex(new[] { "CvFileId" }, "IX_Application_CvFileId").HasDatabaseName("IX_Application_CvFileId");
        builder.HasIndex(new[] { "DecidedBy" }, "IX_Application_DecidedBy").HasDatabaseName("IX_Application_DecidedBy");
        builder.HasOne<Student>().WithMany().HasForeignKey("StudentId", "CollegeId").HasPrincipalKey("StudentId", "CollegeId").HasConstraintName("FK_Application_StudentId_CollegeId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Listing>().WithMany().HasForeignKey("ListingId", "CompanyId").HasPrincipalKey("ListingId", "CompanyId").HasConstraintName("FK_Application_ListingId_CompanyId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<FileAsset>().WithMany().HasForeignKey("CvFileId").HasPrincipalKey("FileId").HasConstraintName("FK_Application_CvFileId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("DecidedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Application_DecidedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
