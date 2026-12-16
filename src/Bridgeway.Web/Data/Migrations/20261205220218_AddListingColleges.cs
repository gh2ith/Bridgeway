using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddListingColleges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ListingCollege",
                schema: "recruitment",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'College'"),
                    AddedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AddedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListingCollege", x => new { x.ListingId, x.CollegeId });
                    table.CheckConstraint("CK_ListingCollege_CollegeKind", "[CollegeKind] IN (N'College')");
                    table.ForeignKey(
                        name: "FK_ListingCollege_AddedBy",
                        column: x => x.AddedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_ListingCollege_CollegeId_CollegeKind",
                        columns: x => new { x.CollegeId, x.CollegeKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_ListingCollege_ListingId",
                        column: x => x.ListingId,
                        principalSchema: "recruitment",
                        principalTable: "Listing",
                        principalColumn: "ListingId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ListingCollege_AddedBy",
                schema: "recruitment",
                table: "ListingCollege",
                column: "AddedBy");

            migrationBuilder.CreateIndex(
                name: "IX_ListingCollege_CollegeId_CollegeKind",
                schema: "recruitment",
                table: "ListingCollege",
                columns: new[] { "CollegeId", "CollegeKind" });

            // Existing listings keep their reach: target every college linked to the listing's company (active or paused),
            // plus colleges with applications to it (LinkPartnershipsExplicitly, which runs after this, links those pairs).
            migrationBuilder.Sql("""
                INSERT INTO [recruitment].[ListingCollege] ([ListingId], [CollegeId], [CollegeKind], [AddedBy], [AddedAt])
                SELECT l.[ListingId], c.[CollegeId], N'College', l.[CreatedBy], SYSUTCDATETIME()
                FROM [recruitment].[Listing] AS l
                CROSS APPLY (
                    SELECT p.[CollegeId] FROM [core].[Partnership] AS p WHERE p.[CompanyId] = l.[CompanyId]
                    UNION
                    SELECT a.[CollegeId] FROM [recruitment].[Application] AS a WHERE a.[CompanyId] = l.[CompanyId]
                ) AS c
                WHERE l.[DeletedAt] IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ListingCollege",
                schema: "recruitment");
        }
    }
}
