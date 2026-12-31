using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceScheduleAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsGenerated",
                schema: "Scheduling",
                table: "SchedulePatterns",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AssignmentType",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Remarks",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RotationStartPosition",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkingDays",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE assignment
                SET assignment.[Name] = LEFT(ISNULL(pattern.[Name], N'Schedule') + N' · ' + CONVERT(nvarchar(10), assignment.[EffectiveFrom], 23), 150),
                    assignment.[RotationStartPosition] =
                        CASE WHEN pattern.[CycleLength] > 0 THEN
                            (((DATEDIFF(day, assignment.[CycleAnchorDate], assignment.[EffectiveFrom]) % pattern.[CycleLength])
                                + pattern.[CycleLength]) % pattern.[CycleLength]) + 1
                        ELSE NULL END
                FROM [Scheduling].[EmployeeScheduleAssignments] AS assignment
                INNER JOIN [Scheduling].[SchedulePatterns] AS pattern
                    ON pattern.[CompanyId] = assignment.[CompanyId] AND pattern.[Id] = assignment.[PatternVersionId]
                WHERE assignment.[AssignmentType] = 2;
                """);

            migrationBuilder.CreateTable(
                name: "SchedulingOperations",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchedulingOperations", x => new { x.CompanyId, x.OperationId });
                    table.CheckConstraint("CK_SchedulingOperations_Kind", "[Kind] IN ('assignment', 'publication')");
                    table.ForeignKey(
                        name: "FK_SchedulingOperations_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleAssignments_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                columns: new[] { "CompanyId", "ShiftRevisionId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeScheduleAssignments_Type",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                sql: "([AssignmentType] = 2 AND [ShiftRevisionId] IS NULL AND [WorkingDays] IS NULL AND ([RotationStartPosition] IS NULL OR [RotationStartPosition] BETWEEN 1 AND 56)) OR ([AssignmentType] = 1 AND [ShiftRevisionId] IS NOT NULL AND [WorkingDays] IS NOT NULL AND [RotationStartPosition] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeScheduleAssignments_ShiftDefinitions_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                columns: new[] { "CompanyId", "ShiftRevisionId" },
                principalSchema: "Scheduling",
                principalTable: "ShiftDefinitions",
                principalColumns: new[] { "CompanyId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeScheduleAssignments_ShiftDefinitions_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropTable(
                name: "SchedulingOperations",
                schema: "Scheduling");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeScheduleAssignments_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeScheduleAssignments_Type",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "IsGenerated",
                schema: "Scheduling",
                table: "SchedulePatterns");

            migrationBuilder.DropColumn(
                name: "AssignmentType",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "Name",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "Remarks",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "RotationStartPosition",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");

            migrationBuilder.DropColumn(
                name: "WorkingDays",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");
        }
    }
}
