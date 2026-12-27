using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Scheduling");

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Entity = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecordKey = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Fields = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShiftDefinitions",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndDayOffset = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_ShiftDefinitions", x => x.Id);
                    table.UniqueConstraint("AK_ShiftDefinitions_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ShiftDefinitions_Duration", "[EndDayOffset] IN (0, 1) AND DATEDIFF(minute, [StartTime], [EndTime]) + [EndDayOffset] * 1440 BETWEEN 1 AND 1439");
                    table.ForeignKey(
                        name: "FK_ShiftDefinitions_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftBreaks",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartMinute = table.Column<int>(type: "int", nullable: false),
                    EndMinute = table.Column<int>(type: "int", nullable: false),
                    IsPaid = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftBreaks", x => new { x.CompanyId, x.ShiftDefinitionId, x.StartMinute });
                    table.CheckConstraint("CK_ShiftBreaks_Interval", "[StartMinute] >= 0 AND [EndMinute] > [StartMinute]");
                    table.ForeignKey(
                        name: "FK_ShiftBreaks_ShiftDefinitions_CompanyId_ShiftDefinitionId",
                        columns: x => new { x.CompanyId, x.ShiftDefinitionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftDefinitions_CompanyId_IsCurrent_Code",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                columns: new[] { "CompanyId", "IsCurrent", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftDefinitions_CompanyId_ShiftId_Version",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                columns: new[] { "CompanyId", "ShiftId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "ShiftBreaks",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "ShiftDefinitions",
                schema: "Scheduling");
        }
    }
}
