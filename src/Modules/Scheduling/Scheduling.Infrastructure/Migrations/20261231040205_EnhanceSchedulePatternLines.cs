using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceSchedulePatternLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Scheduling",
                table: "SchedulePatterns",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "EndDayOffsetOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "EndTimeOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LineName",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Location",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SchedulingModeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShiftCodeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShiftNameSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShiftTypeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "StartTimeOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                type: "time",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE [d]
                SET [ShiftCodeSnapshot] = [s].[Code],
                    [ShiftNameSnapshot] = [s].[Name],
                    [ShiftTypeSnapshot] = [s].[ShiftType],
                    [SchedulingModeSnapshot] = [s].[SchedulingMode]
                FROM [Scheduling].[SchedulePatternDays] AS [d]
                INNER JOIN [Scheduling].[ShiftDefinitions] AS [s]
                    ON [s].[CompanyId] = [d].[CompanyId] AND [s].[Id] = [d].[ShiftRevisionId]
                WHERE [d].[ShiftRevisionId] IS NOT NULL
                  AND ([d].[ShiftCodeSnapshot] IS NULL OR [d].[ShiftNameSnapshot] IS NULL
                       OR [d].[ShiftTypeSnapshot] IS NULL OR [d].[SchedulingModeSnapshot] IS NULL);
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SchedulePatternDays_Overrides",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                sql: "([ShiftRevisionId] IS NULL AND [StartTimeOverride] IS NULL AND [EndTimeOverride] IS NULL AND [EndDayOffsetOverride] IS NULL) OR ([ShiftRevisionId] IS NOT NULL AND (([StartTimeOverride] IS NULL AND [EndTimeOverride] IS NULL AND [EndDayOffsetOverride] IS NULL) OR ([StartTimeOverride] IS NOT NULL AND [EndTimeOverride] IS NOT NULL AND [EndDayOffsetOverride] IN (0, 1))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SchedulePatternDays_Snapshots",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                sql: "([ShiftRevisionId] IS NULL AND [ShiftCodeSnapshot] IS NULL AND [ShiftNameSnapshot] IS NULL AND [ShiftTypeSnapshot] IS NULL AND [SchedulingModeSnapshot] IS NULL) OR ([ShiftRevisionId] IS NOT NULL AND [ShiftCodeSnapshot] IS NOT NULL AND [ShiftNameSnapshot] IS NOT NULL AND [ShiftTypeSnapshot] IS NOT NULL AND [SchedulingModeSnapshot] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SchedulePatternDays_Overrides",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SchedulePatternDays_Snapshots",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Scheduling",
                table: "SchedulePatterns");

            migrationBuilder.DropColumn(
                name: "EndDayOffsetOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "EndTimeOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "LineName",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "Location",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "SchedulingModeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "ShiftCodeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "ShiftNameSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "ShiftTypeSnapshot",
                schema: "Scheduling",
                table: "SchedulePatternDays");

            migrationBuilder.DropColumn(
                name: "StartTimeOverride",
                schema: "Scheduling",
                table: "SchedulePatternDays");
        }
    }
}
