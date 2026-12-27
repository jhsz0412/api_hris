using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSchedulePatterns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SchedulePatterns",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatternId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CycleLength = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchedulePatterns", x => x.Id);
                    table.UniqueConstraint("AK_SchedulePatterns_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_SchedulePatterns_CycleLength", "([Kind] = 1 AND [CycleLength] = 7) OR ([Kind] = 2 AND [CycleLength] BETWEEN 1 AND 56)");
                    table.ForeignKey(
                        name: "FK_SchedulePatterns_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SchedulePatternDays",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PatternVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayNumber = table.Column<int>(type: "int", nullable: false),
                    ShiftRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchedulePatternDays", x => new { x.CompanyId, x.PatternVersionId, x.DayNumber });
                    table.CheckConstraint("CK_SchedulePatternDays_DayNumber", "[DayNumber] BETWEEN 1 AND 56");
                    table.ForeignKey(
                        name: "FK_SchedulePatternDays_SchedulePatterns_CompanyId_PatternVersionId",
                        columns: x => new { x.CompanyId, x.PatternVersionId },
                        principalSchema: "Scheduling",
                        principalTable: "SchedulePatterns",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SchedulePatternDays_ShiftDefinitions_CompanyId_ShiftRevisionId",
                        columns: x => new { x.CompanyId, x.ShiftRevisionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_SchedulePatternDays_CompanyId_ShiftRevisionId",
                schema: "Scheduling",
                table: "SchedulePatternDays",
                columns: new[] { "CompanyId", "ShiftRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_SchedulePatterns_CompanyId_IsCurrent_Code",
                schema: "Scheduling",
                table: "SchedulePatterns",
                columns: new[] { "CompanyId", "IsCurrent", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_SchedulePatterns_CompanyId_PatternId_Version",
                schema: "Scheduling",
                table: "SchedulePatterns",
                columns: new[] { "CompanyId", "PatternId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SchedulePatternDays",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "SchedulePatterns",
                schema: "Scheduling");
        }
    }
}
