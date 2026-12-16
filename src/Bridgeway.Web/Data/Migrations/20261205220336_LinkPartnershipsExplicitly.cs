using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <summary>
    /// Partnerships become opt-in: a college and a company are linked only when a partnership row exists.
    /// Before this, a missing row meant "linked". To keep existing work running, this adds an Active row for every
    /// college and company pair that already has an application and no row. Pairs with no history stay unlinked.
    /// </summary>
    public partial class LinkPartnershipsExplicitly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @admin uniqueidentifier = (SELECT TOP (1) [UserId] FROM [core].[UserAccount] WHERE [Role] = N'PlatformAdmin' ORDER BY [CreatedAt]);
                IF @admin IS NOT NULL
                    INSERT INTO [core].[Partnership] ([CollegeId], [CompanyId], [Status], [CreatedBy])
                    SELECT DISTINCT a.[CollegeId], a.[CompanyId], N'Active', @admin
                    FROM [recruitment].[Application] AS a
                    WHERE NOT EXISTS (SELECT 1 FROM [core].[Partnership] AS p WHERE p.[CollegeId] = a.[CollegeId] AND p.[CompanyId] = a.[CompanyId]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data only. The added rows cannot be told apart from links made later, so they are kept.
        }
    }
}
