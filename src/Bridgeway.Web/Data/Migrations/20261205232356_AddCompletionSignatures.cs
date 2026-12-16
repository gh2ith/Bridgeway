using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCompletionSignatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "SignaturePng",
                schema: "training",
                table: "Evaluation",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SignedAt",
                schema: "training",
                table: "Evaluation",
                type: "datetime2(3)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignerName",
                schema: "training",
                table: "Evaluation",
                type: "nvarchar(160)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignerTitle",
                schema: "training",
                table: "Evaluation",
                type: "nvarchar(400)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SignaturePng",
                schema: "training",
                table: "Evaluation");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                schema: "training",
                table: "Evaluation");

            migrationBuilder.DropColumn(
                name: "SignerName",
                schema: "training",
                table: "Evaluation");

            migrationBuilder.DropColumn(
                name: "SignerTitle",
                schema: "training",
                table: "Evaluation");
        }
    }
}
