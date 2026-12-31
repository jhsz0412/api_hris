using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompleteSchedulingReferencesAndFlexibleWindows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.AddColumn<int>(
                name: "CoreEndDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CoreStartDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "LatestTimeInDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "LatestTimeOutDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkLocationId",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "([CoreStart] IS NULL AND [CoreEnd] IS NULL) OR ([CoreStart] IS NOT NULL AND [CoreEnd] IS NOT NULL AND DATEDIFF(minute, [CoreStart], [CoreEnd]) + ([CoreEndDayOffset] - [CoreStartDayOffset]) * 1440 > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleOffsets",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "[LatestTimeInDayOffset] IN (0, 1) AND [LatestTimeOutDayOffset] IN (0, 1) AND [CoreStartDayOffset] IN (0, 1) AND [CoreEndDayOffset] IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleOffsets",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "CoreEndDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "CoreStartDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "LatestTimeInDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "LatestTimeOutDayOffset",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "WorkLocationId",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "([CoreStart] IS NULL AND [CoreEnd] IS NULL) OR ([CoreStart] IS NOT NULL AND [CoreEnd] IS NOT NULL AND [CoreStart] < [CoreEnd])");
        }
    }
}
