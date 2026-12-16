using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCompletionReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompletionReturn",
                schema: "training",
                columns: table => new
                {
                    ReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromRole = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    ToRole = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", nullable: false),
                    ReturnedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompletionReturn", x => x.ReturnId);
                    table.CheckConstraint("CK_CompletionReturn_Route", "([FromRole]=N'Supervisor' AND [ToRole]=N'Company') OR ([FromRole]=N'College' AND [ToRole]=N'Supervisor')");
                    table.ForeignKey(
                        name: "FK_CompletionReturn_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                    table.ForeignKey(
                        name: "FK_CompletionReturn_ReturnedBy",
                        column: x => x.ReturnedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompletionReturn_Placement",
                schema: "training",
                table: "CompletionReturn",
                columns: new[] { "PlacementId", "ReturnedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CompletionReturn_ReturnedBy",
                schema: "training",
                table: "CompletionReturn",
                column: "ReturnedBy");

            migrationBuilder.CreateIndex(
                name: "UX_CompletionReturn_Open",
                schema: "training",
                table: "CompletionReturn",
                column: "PlacementId",
                unique: true,
                filter: "[ResolvedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompletionReturn",
                schema: "training");
        }
    }
}
