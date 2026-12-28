using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotLeaveScheduleIntervals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CalendarRevision",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "nvarchar(180)",
                maxLength: 180,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CalendarTimeZoneId",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CoveredIntervalsJson",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CalendarRevision",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "CalendarTimeZoneId",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "CoveredIntervalsJson",
                schema: "Leave",
                table: "LeaveApplicationDays");
        }
    }
}
