using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceShiftOvertimeAndNightDifferential : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OvertimeAllowAfterShift",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OvertimeAllowBeforeShift",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeAutoBreakDeductionMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeAutoBreakThresholdMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMaximumApplicationMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMaximumDailyMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMaximumUnpaidBreakMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMinimumApplicationMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMinimumDailyMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShiftNightDifferentialWindows",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Enabled = table.Column<bool>(type: "bit", nullable: false),
                    StartDayOffset = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndDayOffset = table.Column<int>(type: "int", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftNightDifferentialWindows", x => new { x.CompanyId, x.ShiftDefinitionId, x.Kind });
                    table.CheckConstraint("CK_ShiftNightDifferentialWindows_KindOffsets", "[Kind] IN (1, 2) AND [StartDayOffset] BETWEEN 0 AND 2 AND [EndDayOffset] BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_ShiftNightDifferentialWindows_ShiftDefinitions_CompanyId_ShiftDefinitionId",
                        columns: x => new { x.CompanyId, x.ShiftDefinitionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShiftDefinitions_Overtime",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                sql: "([OvertimeMaximumApplicationMinutes] IS NULL OR [OvertimeMaximumApplicationMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMaximumUnpaidBreakMinutes] IS NULL OR [OvertimeMaximumUnpaidBreakMinutes] BETWEEN 0 AND 1439) AND ([OvertimeMaximumDailyMinutes] IS NULL OR [OvertimeMaximumDailyMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMinimumDailyMinutes] IS NULL OR [OvertimeMinimumDailyMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMinimumApplicationMinutes] IS NULL OR [OvertimeMinimumApplicationMinutes] BETWEEN 0 AND 1440) AND ([OvertimeAutoBreakThresholdMinutes] IS NULL OR [OvertimeAutoBreakThresholdMinutes] BETWEEN 0 AND 1440) AND ([OvertimeAutoBreakDeductionMinutes] IS NULL OR [OvertimeAutoBreakDeductionMinutes] BETWEEN 0 AND 1440)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftNightDifferentialWindows",
                schema: "Scheduling");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ShiftDefinitions_Overtime",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeAllowAfterShift",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeAllowBeforeShift",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeAutoBreakDeductionMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeAutoBreakThresholdMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeMaximumApplicationMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeMaximumDailyMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeMaximumUnpaidBreakMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeMinimumApplicationMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "OvertimeMinimumDailyMinutes",
                schema: "Scheduling",
                table: "ShiftDefinitions");
        }
    }
}
