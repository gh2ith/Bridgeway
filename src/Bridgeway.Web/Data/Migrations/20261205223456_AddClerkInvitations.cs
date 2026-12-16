using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClerkInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InvitationId",
                schema: "core",
                table: "UserAccount",
                type: "nvarchar(64)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitationRevokedAt",
                schema: "core",
                table: "UserAccount",
                type: "datetime2(3)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitedAt",
                schema: "core",
                table: "UserAccount",
                type: "datetime2(3)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InvitationId",
                schema: "core",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "InvitationRevokedAt",
                schema: "core",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "InvitedAt",
                schema: "core",
                table: "UserAccount");
        }
    }
}
