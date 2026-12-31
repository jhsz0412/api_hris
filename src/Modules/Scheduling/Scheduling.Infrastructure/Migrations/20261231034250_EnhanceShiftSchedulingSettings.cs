using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceShiftSchedulingSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BreakRule",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "CoreEnd",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "CoreStart",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "EarliestTimeIn",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "GracePeriodEnabled",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "GracePeriodMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "LatestTimeIn",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "LatestTimeOut",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PostCaptureMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PreCaptureMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RequiredNetMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SchedulingMode",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "StartFromGrace",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "([CoreStart] IS NULL AND [CoreEnd] IS NULL) OR ([CoreStart] IS NOT NULL AND [CoreEnd] IS NOT NULL AND [CoreStart] < [CoreEnd])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_Scheduling",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "[SchedulingMode] IN (1, 2, 3) AND [GracePeriodMinutes] BETWEEN 0 AND 240 AND [PreCaptureMinutes] BETWEEN 0 AND 720 AND [PostCaptureMinutes] BETWEEN 0 AND 720 AND [BreakRule] IN (1, 2) AND ([RequiredNetMinutes] IS NULL OR [RequiredNetMinutes] BETWEEN 1 AND 1440)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_FlexibleHours",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_Scheduling",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "BreakRule",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "CoreEnd",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "CoreStart",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "EarliestTimeIn",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "GracePeriodEnabled",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "GracePeriodMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "LatestTimeIn",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "LatestTimeOut",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "PostCaptureMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "PreCaptureMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "RequiredNetMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "SchedulingMode",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "StartFromGrace",
                schema: "Scheduling",
                table: "ShiftDefinitions");
        }
    }
}
