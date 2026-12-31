using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExtendScheduleChangesForDateRanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AppliedRevisionsJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LinesJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AppliedRevisionsJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications");

            migrationBuilder.DropColumn(
                name: "LinesJson",
                schema: "Scheduling",
                table: "ScheduleChangeApplications");
        }
    }
}
