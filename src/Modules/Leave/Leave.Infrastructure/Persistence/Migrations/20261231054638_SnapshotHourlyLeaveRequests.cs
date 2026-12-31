using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotHourlyLeaveRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveApplicationDays_Portion",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.AddColumn<string>(
                name: "SubmittedPolicyName",
                schema: "Leave",
                table: "LeaveApplications",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "SubmittedPolicyVersion",
                schema: "Leave",
                table: "LeaveApplications",
                type: "varbinary(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CoveredMinutes",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndsAtLocal",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HourlyDays",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartsAtLocal",
                schema: "Leave",
                table: "LeaveApplicationDays",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveApplicationDays_Portion",
                schema: "Leave",
                table: "LeaveApplicationDays",
                sql: "([Portion] IN (1, 3, 4) AND [HourlyDays] IS NULL) OR ([Portion] = 5 AND [HourlyDays] IS NOT NULL AND [HourlyDays] > 0 AND [HourlyDays] <= 1 AND [CoveredMinutes] IS NOT NULL AND [CoveredMinutes] > 0 AND [StartsAtLocal] IS NOT NULL AND [EndsAtLocal] IS NOT NULL AND [StartsAtLocal] < [EndsAtLocal])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveApplicationDays_Portion",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "SubmittedPolicyName",
                schema: "Leave",
                table: "LeaveApplications");

            migrationBuilder.DropColumn(
                name: "SubmittedPolicyVersion",
                schema: "Leave",
                table: "LeaveApplications");

            migrationBuilder.DropColumn(
                name: "CoveredMinutes",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "EndsAtLocal",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "HourlyDays",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.DropColumn(
                name: "StartsAtLocal",
                schema: "Leave",
                table: "LeaveApplicationDays");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveApplicationDays_Portion",
                schema: "Leave",
                table: "LeaveApplicationDays",
                sql: "[Portion] IN (1, 3, 4)");
        }
    }
}
