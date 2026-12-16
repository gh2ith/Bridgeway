using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlacementEndRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EndType",
                schema: "training",
                table: "Placement",
                type: "nvarchar(16)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlacementEndRequest",
                schema: "training",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequesterRole = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    EndType = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1500)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Open'"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    SupervisorNote = table.Column<string>(type: "nvarchar(1500)", nullable: true),
                    SupervisorNoteBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupervisorNoteAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(1500)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlacementEndRequest", x => x.RequestId);
                    table.CheckConstraint("CK_PlacementEndRequest_Decision", "([Status]=N'Open' AND [DecidedBy] IS NULL AND [DecidedAt] IS NULL) OR ([Status]<>N'Open' AND [DecidedBy] IS NOT NULL AND [DecidedAt] IS NOT NULL)");
                    table.CheckConstraint("CK_PlacementEndRequest_Note", "([SupervisorNote] IS NULL AND [SupervisorNoteBy] IS NULL AND [SupervisorNoteAt] IS NULL) OR ([SupervisorNote] IS NOT NULL AND [SupervisorNoteBy] IS NOT NULL AND [SupervisorNoteAt] IS NOT NULL)");
                    table.CheckConstraint("CK_PlacementEndRequest_Reason", "NULLIF(LTRIM(RTRIM([Reason])),N'') IS NOT NULL");
                    table.CheckConstraint("CK_PlacementEndRequest_Requester", "([RequesterRole]=N'Student' AND [EndType] IN (N'Withdrawal', N'Transfer')) OR ([RequesterRole]=N'CompanyAdmin' AND [EndType] IN (N'Termination', N'Transfer'))");
                    table.CheckConstraint("CK_PlacementEndRequest_Status", "[Status] IN (N'Open', N'Approved', N'Declined', N'Cancelled')");
                    table.ForeignKey(
                        name: "FK_PlacementEndRequest_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_PlacementEndRequest_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                    table.ForeignKey(
                        name: "FK_PlacementEndRequest_RequestedBy",
                        column: x => x.RequestedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_PlacementEndRequest_SupervisorNoteBy",
                        column: x => x.SupervisorNoteBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Placement_EndType",
                schema: "training",
                table: "Placement",
                sql: "[EndType] IS NULL OR ([Status]=N'Left' AND [EndType] IN (N'Withdrawal', N'Termination', N'Transfer'))");

            migrationBuilder.CreateIndex(
                name: "IX_PlacementEndRequest_DecidedBy",
                schema: "training",
                table: "PlacementEndRequest",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PlacementEndRequest_PlacementId",
                schema: "training",
                table: "PlacementEndRequest",
                column: "PlacementId");

            migrationBuilder.CreateIndex(
                name: "IX_PlacementEndRequest_RequestedBy",
                schema: "training",
                table: "PlacementEndRequest",
                column: "RequestedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PlacementEndRequest_SupervisorNoteBy",
                schema: "training",
                table: "PlacementEndRequest",
                column: "SupervisorNoteBy");

            migrationBuilder.CreateIndex(
                name: "UX_PlacementEndRequest_Open",
                schema: "training",
                table: "PlacementEndRequest",
                column: "PlacementId",
                unique: true,
                filter: "[Status]=N'Open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlacementEndRequest",
                schema: "training");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Placement_EndType",
                schema: "training",
                table: "Placement");

            migrationBuilder.DropColumn(
                name: "EndType",
                schema: "training",
                table: "Placement");
        }
    }
}
