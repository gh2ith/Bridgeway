using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class StudentOfferDecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Application_Status",
                schema: "recruitment",
                table: "Application");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Application_Status",
                schema: "recruitment",
                table: "Application",
                sql: "[Status] IN (N'Pending', N'Offered', N'Declined', N'Accepted', N'Placed', N'Rejected', N'Withdrawn', N'Closed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Application_Status",
                schema: "recruitment",
                table: "Application");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Application_Status",
                schema: "recruitment",
                table: "Application",
                sql: "[Status] IN (N'Pending', N'Accepted', N'Placed', N'Rejected', N'Withdrawn', N'Closed')");
        }
    }
}
