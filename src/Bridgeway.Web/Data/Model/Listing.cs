using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Company-owned opportunity with its current content and platform moderation. Content changes return it to review; applications keep their own copy of what was agreed.</summary>
public sealed class Listing
{
    public Guid ListingId { get; set; }
    public Guid CompanyId { get; set; }
    public string CompanyKind { get; set; } = "Company";
    public string Title { get; set; } = default!;
    public string Category { get; set; } = default!;
    public string? CategoryLabel { get; set; }
    public string City { get; set; } = default!;
    public string WorkplaceMode { get; set; } = default!;
    public string Description { get; set; } = default!;
    public int Capacity { get; set; }
    public DateOnly ApplicationDeadline { get; set; }
    public string SkillsJson { get; set; } = "[]";
    public string PrerequisitesJson { get; set; } = "[]";
    public string QuestionsJson { get; set; } = "[]";
    public string ScheduleJson { get; set; } = default!;
    public int ContentRevision { get; set; } = 1;
    public string Status { get; set; } = "Pending review";
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public string? DeletedFromStatus { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
    public void Configure(EntityTypeBuilder<Listing> builder)
    {
        builder.ToTable("Listing", "recruitment", t =>
        {
            t.HasCheckConstraint("CK_Listing_Description_Length", "DATALENGTH([Description])<=12000");
            t.HasCheckConstraint("CK_Listing_CompanyKind", "[CompanyKind] IN (N'Company')");
            t.HasCheckConstraint("CK_Listing_WorkplaceMode", "[WorkplaceMode] IN (N'On-site', N'Hybrid', N'Remote')");
            t.HasCheckConstraint("CK_Listing_Status", "[Status] IN (N'Pending review', N'Published', N'Rejected', N'Paused', N'Deleted')");
            t.HasCheckConstraint("CK_Listing_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Listing_PrerequisitesJson", "ISJSON([PrerequisitesJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Listing_QuestionsJson", "ISJSON([QuestionsJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Listing_ScheduleJson", "ISJSON([ScheduleJson], ARRAY)=1");
            t.HasCheckConstraint("CK_Listing_SchedulePresent", "JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");
            t.HasCheckConstraint("CK_Listing_Bounds", "[Capacity] BETWEEN 1 AND 500 AND [ContentRevision]>0");
            t.HasCheckConstraint("CK_Listing_Reason", "[Status] NOT IN (N'Rejected',N'Paused') OR (NULLIF(LTRIM(RTRIM([DecisionReason])),N'') IS NOT NULL AND [DecidedBy] IS NOT NULL AND [DecidedAt] IS NOT NULL)");
        });
        builder.HasKey("ListingId").HasName("PK_Listing");
        builder.HasAlternateKey("ListingId", "CompanyId").HasName("UQ_Listing_Scope");
        builder.Property<Guid>("ListingId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("CompanyId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("CompanyKind").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Company'");
        builder.Property<string>("Title").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("Category").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string?>("CategoryLabel").HasColumnType("nvarchar(100)");
        builder.Property<string>("City").HasColumnType("nvarchar(100)").IsRequired();
        builder.Property<string>("WorkplaceMode").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("Description").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property<int>("Capacity").HasColumnType("int").IsRequired();
        builder.Property<DateOnly>("ApplicationDeadline").HasColumnType("date").IsRequired();
        builder.Property<string>("SkillsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("PrerequisitesJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("QuestionsJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'[]'");
        builder.Property<string>("ScheduleJson").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property<int>("ContentRevision").HasColumnType("int").IsRequired().HasDefaultValueSql("1");
        builder.Property<string>("Status").HasColumnType("nvarchar(20)").IsRequired().HasDefaultValueSql("N'Pending review'");
        builder.Property<Guid?>("DecidedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime?>("DecidedAt").HasColumnType("datetime2(3)");
        builder.Property<string?>("DecisionReason").HasColumnType("nvarchar(2000)");
        builder.Property<string?>("DeletedFromStatus").HasColumnType("nvarchar(20)");
        builder.Property<DateTime?>("DeletedAt").HasColumnType("datetime2(3)");
        builder.Property<Guid>("CreatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.HasIndex(new[] { "Status", "ApplicationDeadline" }, "IX_Listing_Discovery").HasDatabaseName("IX_Listing_Discovery");
        builder.HasIndex(new[] { "CompanyId", "CompanyKind" }, "IX_Listing_CompanyId_CompanyKind").HasDatabaseName("IX_Listing_CompanyId_CompanyKind");
        builder.HasIndex(new[] { "CreatedBy" }, "IX_Listing_CreatedBy").HasDatabaseName("IX_Listing_CreatedBy");
        builder.HasIndex(new[] { "DecidedBy" }, "IX_Listing_DecidedBy").HasDatabaseName("IX_Listing_DecidedBy");
        builder.HasOne<Organization>().WithMany().HasForeignKey("CompanyId", "CompanyKind").HasPrincipalKey("OrganizationId", "Kind").HasConstraintName("FK_Listing_CompanyId_CompanyKind").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CreatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Listing_CreatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("DecidedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Listing_DecidedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
