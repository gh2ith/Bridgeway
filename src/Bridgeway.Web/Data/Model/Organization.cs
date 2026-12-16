using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>College or host company. A college row also holds its one shared training program; a company row holds none.</summary>
public sealed class Organization
{
    public Guid OrganizationId { get; set; }
    public string Kind { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string ReferenceCode { get; set; } = default!;
    public string? City { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
    public string? Industry { get; set; }
    public string? About { get; set; }
    public string Status { get; set; } = "Active";
    public int? RequiredHours { get; set; }
    public int? MinimumWeeks { get; set; }
    public int? MaximumWeeklyHours { get; set; }
    public DateTime? ProgramUpdatedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("Organization", "core", t =>
        {
            t.HasCheckConstraint("CK_Organization_Kind", "[Kind] IN (N'College', N'Company')");
            t.HasCheckConstraint("CK_Organization_Status", "[Status] IN (N'Active', N'Inactive')");
            t.HasCheckConstraint("CK_Organization_Program", "([Kind]=N'College' AND [ProgramUpdatedAt] IS NOT NULL AND [RequiredHours] BETWEEN 1 AND 8736 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)) OR ([Kind]=N'Company' AND [RequiredHours] IS NULL AND [MinimumWeeks] IS NULL AND [MaximumWeeklyHours] IS NULL AND [ProgramUpdatedAt] IS NULL)");
        });
        builder.HasKey("OrganizationId").HasName("PK_Organization");
        builder.HasAlternateKey("ReferenceCode").HasName("UQ_Organization_Reference");
        builder.HasAlternateKey("OrganizationId", "Kind").HasName("UQ_Organization_Kind");
        builder.Property<Guid>("OrganizationId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<string>("Kind").HasColumnType("nvarchar(16)").IsRequired();
        builder.Property<string>("Name").HasColumnType("nvarchar(200)").IsRequired();
        builder.Property<string>("ReferenceCode").HasColumnType("nvarchar(40)").IsRequired();
        builder.Property<string?>("City").HasColumnType("nvarchar(100)");
        builder.Property<string?>("Address").HasColumnType("nvarchar(300)");
        builder.Property<string?>("Phone").HasColumnType("nvarchar(30)");
        builder.Property<string?>("Website").HasColumnType("nvarchar(300)");
        builder.Property<string?>("Industry").HasColumnType("nvarchar(160)");
        builder.Property<string?>("About").HasColumnType("nvarchar(4000)");
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Active'");
        builder.Property<int?>("RequiredHours").HasColumnType("int");
        builder.Property<int?>("MinimumWeeks").HasColumnType("int");
        builder.Property<int?>("MaximumWeeklyHours").HasColumnType("int");
        builder.Property<DateTime?>("ProgramUpdatedAt").HasColumnType("datetime2(3)");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
    }
}
