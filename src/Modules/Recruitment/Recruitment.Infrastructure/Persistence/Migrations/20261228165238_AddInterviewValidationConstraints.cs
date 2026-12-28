using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInterviewValidationConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Interviews_Schedule",
                schema: "recruitment",
                table: "Interviews",
                sql: "([Location] IS NOT NULL AND [MeetingUrl] IS NULL) OR ([Location] IS NULL AND [MeetingUrl] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Interviews_Scorecard",
                schema: "recruitment",
                table: "Interviews",
                sql: "[ScorecardJson] IS NULL OR ISJSON([ScorecardJson]) = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Interviews_Schedule",
                schema: "recruitment",
                table: "Interviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Interviews_Scorecard",
                schema: "recruitment",
                table: "Interviews");
        }
    }
}
