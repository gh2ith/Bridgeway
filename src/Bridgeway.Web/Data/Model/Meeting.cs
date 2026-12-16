using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>An academic meeting belongs to its original academic assignment; a company interview belongs to its original application. The row holds the current schedule; earlier schedules and responses are in History.</summary>
public sealed class Meeting
{
    public Guid MeetingId { get; set; }
    public string Kind { get; set; } = default!;
    public Guid? ApplicationId { get; set; }
    public Guid? AssignmentId { get; set; }
    public string Status { get; set; } = "Requested";
    public int RevisionNumber { get; set; } = 1;
    public string? Title { get; set; }
    public DateTime StartsAt { get; set; }
    public int DurationMinutes { get; set; }
    public string Mode { get; set; } = default!;
    public string? Location { get; set; }
    public string? MeetingUrl { get; set; }
    public string? Preparation { get; set; }
    public DateTime? AlternativeStartsAt { get; set; }
    public Guid RequestedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class MeetingConfiguration : IEntityTypeConfiguration<Meeting>
{
    public void Configure(EntityTypeBuilder<Meeting> builder)
    {
        builder.ToTable("Meeting", "meetings", t =>
        {
            t.HasCheckConstraint("CK_Meeting_Kind", "[Kind] IN (N'Academic', N'Interview')");
            t.HasCheckConstraint("CK_Meeting_Status", "[Status] IN (N'Requested', N'Confirmed', N'Reschedule requested', N'Cancelled', N'Completed')");
            t.HasCheckConstraint("CK_Meeting_Mode", "[Mode] IN (N'Online', N'Phone', N'On site')");
            t.HasCheckConstraint("CK_Meeting_Owner", "([Kind]=N'Academic' AND [AssignmentId] IS NOT NULL AND [ApplicationId] IS NULL) OR ([Kind]=N'Interview' AND [ApplicationId] IS NOT NULL AND [AssignmentId] IS NULL)");
            t.HasCheckConstraint("CK_Meeting_Duration", "[RevisionNumber]>0 AND ([DurationMinutes] IN (15,30,45,60) OR ([Kind]=N'Academic' AND [DurationMinutes]=90))");
            t.HasCheckConstraint("CK_Meeting_Format", "([Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND [MeetingUrl] LIKE N'https://_%') OR ([Kind]=N'Interview' AND [Mode] IN (N'Phone',N'On site') AND [Location] IS NOT NULL AND LEN(TRIM([Location]))>0)");
            t.HasCheckConstraint("CK_Meeting_AcademicSchedule", "[Kind]<>N'Academic' OR ([Title] IS NOT NULL AND LEN(TRIM([Title]))>0 AND [Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END)) COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^a-z0-9.-]%' AND (LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END))=N'zoom.us' OR LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END)) LIKE N'_%.zoom.us') AND (SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/j/[A-Za-z0-9]%' OR SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/my/[A-Za-z0-9]%' OR SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/wc/[A-Za-z0-9]%'))");
            t.HasCheckConstraint("CK_Meeting_SuggestedTime", "[AlternativeStartsAt] IS NULL OR [Status]=N'Reschedule requested'");
        });
        builder.HasKey("MeetingId").HasName("PK_Meeting");
        builder.Property<Guid>("MeetingId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<Guid?>("ApplicationId").HasColumnType("uniqueidentifier");
        builder.Property<Guid?>("AssignmentId").HasColumnType("uniqueidentifier");
        builder.Property<string>("Status").HasColumnType("nvarchar(24)").IsRequired().HasDefaultValueSql("N'Requested'");
        builder.Property<int>("RevisionNumber").HasColumnType("int").IsRequired().HasDefaultValueSql("1");
        builder.Property<string?>("Title").HasColumnType("nvarchar(120)");
        builder.Property<DateTime>("StartsAt").HasColumnType("datetime2(3)").IsRequired();
        builder.Property<int>("DurationMinutes").HasColumnType("int").IsRequired();
        builder.Property<string>("Mode").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string?>("Location").HasColumnType("nvarchar(300)");
        builder.Property<string?>("MeetingUrl").HasColumnType("nvarchar(2048)");
        builder.Property<string?>("Preparation").HasColumnType("nvarchar(2000)");
        builder.Property<DateTime?>("AlternativeStartsAt").HasColumnType("datetime2(3)");
        builder.Property<Guid>("RequestedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "ApplicationId" }, "UX_Meeting_InterviewPerApplication").HasDatabaseName("UX_Meeting_InterviewPerApplication").IsUnique().HasFilter("[ApplicationId] IS NOT NULL");
        builder.HasIndex(new[] { "AssignmentId" }, "IX_Meeting_AssignmentId").HasDatabaseName("IX_Meeting_AssignmentId");
        builder.HasIndex(new[] { "ApplicationId" }, "IX_Meeting_ApplicationId").HasDatabaseName("IX_Meeting_ApplicationId");
        builder.HasIndex(new[] { "RequestedBy" }, "IX_Meeting_RequestedBy").HasDatabaseName("IX_Meeting_RequestedBy");
        builder.HasOne<AcademicAssignment>().WithMany().HasForeignKey("AssignmentId").HasPrincipalKey("AssignmentId").HasConstraintName("FK_Meeting_AssignmentId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Application>().WithMany().HasForeignKey("ApplicationId").HasPrincipalKey("ApplicationId").HasConstraintName("FK_Meeting_ApplicationId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("RequestedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Meeting_RequestedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
