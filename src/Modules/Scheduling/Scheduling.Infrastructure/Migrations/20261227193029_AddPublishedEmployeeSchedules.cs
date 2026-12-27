using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPublishedEmployeeSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeScheduleAssignments",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatternVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CycleAnchorDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeScheduleAssignments", x => x.Id);
                    table.CheckConstraint("CK_EmployeeScheduleAssignments_Range", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
                    table.ForeignKey(
                        name: "FK_EmployeeScheduleAssignments_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmployeeScheduleAssignments_SchedulePatterns_CompanyId_PatternVersionId",
                        columns: x => new { x.CompanyId, x.PatternVersionId },
                        principalSchema: "Scheduling",
                        principalTable: "SchedulePatterns",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "EmployeeScheduleDays",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PatternVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ShiftName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExpectedMinutes = table.Column<int>(type: "int", nullable: false),
                    BreaksJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeScheduleDays", x => x.Id);
                    table.CheckConstraint("CK_EmployeeScheduleDays_Interval", "([StartsAt] IS NULL AND [EndsAt] IS NULL AND [ExpectedMinutes] = 0 AND [ShiftRevisionId] IS NULL) OR ([StartsAt] IS NOT NULL AND [EndsAt] IS NOT NULL AND [EndsAt] > [StartsAt] AND [ExpectedMinutes] >= 0 AND [ShiftRevisionId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_EmployeeScheduleDays_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmployeeScheduleDays_SchedulePatterns_CompanyId_PatternVersionId",
                        columns: x => new { x.CompanyId, x.PatternVersionId },
                        principalSchema: "Scheduling",
                        principalTable: "SchedulePatterns",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmployeeScheduleDays_ShiftDefinitions_CompanyId_ShiftRevisionId",
                        columns: x => new { x.CompanyId, x.ShiftRevisionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleAssignments_CompanyId_EmployeeId_EffectiveFrom",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                columns: new[] { "CompanyId", "EmployeeId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleAssignments_CompanyId_PatternVersionId",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                columns: new[] { "CompanyId", "PatternVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleDays_CompanyId_EmployeeId_IsCurrent_WorkDate",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                columns: new[] { "CompanyId", "EmployeeId", "IsCurrent", "WorkDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleDays_CompanyId_EmployeeId_WorkDate_Revision",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                columns: new[] { "CompanyId", "EmployeeId", "WorkDate", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleDays_CompanyId_PatternVersionId",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                columns: new[] { "CompanyId", "PatternVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScheduleDays_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                columns: new[] { "CompanyId", "ShiftRevisionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeScheduleAssignments",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "EmployeeScheduleDays",
                schema: "Scheduling");
        }
    }
}
