using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Administrator-managed access identity for every role. ExternalAuthSubject links the account to the Clerk user.</summary>
public sealed class UserAccount
{
    public Guid UserId { get; set; }
    public Guid? OrganizationId { get; set; }
    public string Role { get; set; } = default!;
    public string FullName { get; set; } = default!;
    public string Email { get; set; } = default!;
    public string? Phone { get; set; }
    public string? JobTitle { get; set; }
    public string? ExternalAuthSubject { get; set; }
    /// <summary>The Clerk invitation that lets this person set up their own sign-in. Kept after acceptance.</summary>
    public string? InvitationId { get; set; }
    public DateTime? InvitedAt { get; set; }
    public DateTime? InvitationRevokedAt { get; set; }
    public string Status { get; set; } = "Active";
    public Guid? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
    public string PreferencesJson { get; set; } = "{}";
    public string SeenJson { get; set; } = "{}";
}

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        builder.ToTable("UserAccount", "core", t =>
        {
            t.HasCheckConstraint("CK_UserAccount_Role", "[Role] IN (N'PlatformAdmin', N'CollegeAdmin', N'CompanyAdmin', N'Student', N'Supervisor')");
            t.HasCheckConstraint("CK_UserAccount_Status", "[Status] IN (N'Active', N'Suspended')");
            t.HasCheckConstraint("CK_UserAccount_PreferencesJson", "ISJSON([PreferencesJson], OBJECT)=1");
            t.HasCheckConstraint("CK_UserAccount_SeenJson", "ISJSON([SeenJson], OBJECT)=1");
            t.HasCheckConstraint("CK_UserAccount_OrganizationRole", "([Role]=N'PlatformAdmin' AND [OrganizationId] IS NULL) OR ([Role]<>N'PlatformAdmin' AND [OrganizationId] IS NOT NULL)");
        });
        builder.HasKey("UserId").HasName("PK_UserAccount");
        builder.HasAlternateKey("Email").HasName("UQ_UserAccount_Email");
        builder.Property<Guid>("UserId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid?>("OrganizationId").HasColumnType("uniqueidentifier");
        builder.Property<string>("Role").HasColumnType("nvarchar(20)").IsRequired();
        builder.Property<string>("FullName").HasColumnType("nvarchar(160)").IsRequired();
        builder.Property<string>("Email").HasColumnType("nvarchar(254)").IsRequired();
        builder.Property<string?>("Phone").HasColumnType("nvarchar(30)");
        builder.Property<string?>("JobTitle").HasColumnType("nvarchar(160)");
        builder.Property<string?>("ExternalAuthSubject").HasColumnType("nvarchar(256)");
        builder.Property<string?>("InvitationId").HasColumnType("nvarchar(64)");
        builder.Property<DateTime?>("InvitedAt").HasColumnType("datetime2(3)");
        builder.Property<DateTime?>("InvitationRevokedAt").HasColumnType("datetime2(3)");
        builder.Property<string>("Status").HasColumnType("nvarchar(16)").IsRequired().HasDefaultValueSql("N'Active'");
        builder.Property<Guid?>("CreatedBy").HasColumnType("uniqueidentifier");
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<byte[]>("RowVersion").IsRowVersion().IsRequired();
        builder.Property<string>("PreferencesJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'{}'");
        builder.Property<string>("SeenJson").HasColumnType("nvarchar(max)").IsRequired().HasDefaultValueSql("N'{}'");
        builder.HasIndex(new[] { "ExternalAuthSubject" }, "UX_UserAccount_AuthSubject").HasDatabaseName("UX_UserAccount_AuthSubject").IsUnique().HasFilter("[ExternalAuthSubject] IS NOT NULL");
        builder.HasIndex(new[] { "OrganizationId" }, "IX_UserAccount_OrganizationId").HasDatabaseName("IX_UserAccount_OrganizationId");
        builder.HasIndex(new[] { "CreatedBy" }, "IX_UserAccount_CreatedBy").HasDatabaseName("IX_UserAccount_CreatedBy");
        builder.HasOne<Organization>().WithMany().HasForeignKey("OrganizationId").HasPrincipalKey("OrganizationId").HasConstraintName("FK_UserAccount_OrganizationId").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CreatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_UserAccount_CreatedBy").IsRequired(false).OnDelete(DeleteBehavior.NoAction);
    }
}
