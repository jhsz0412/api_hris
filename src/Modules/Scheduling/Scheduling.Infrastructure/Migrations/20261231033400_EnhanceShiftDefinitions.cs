using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceShiftDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ShiftType",
                schema: "Scheduling",
                table: "ShiftDefinitions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "ShiftSegments",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartMinute = table.Column<int>(type: "int", nullable: false),
                    EndMinute = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftSegments", x => new { x.CompanyId, x.ShiftDefinitionId, x.StartMinute });
                    table.CheckConstraint("CK_ShiftSegments_Interval", "[StartMinute] >= 0 AND [EndMinute] > [StartMinute] AND [EndMinute] <= 2880");
                    table.ForeignKey(
                        name: "FK_ShiftSegments_ShiftDefinitions_CompanyId_ShiftDefinitionId",
                        columns: x => new { x.CompanyId, x.ShiftDefinitionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO [Scheduling].[ShiftSegments] ([CompanyId], [ShiftDefinitionId], [StartMinute], [EndMinute])
                SELECT [CompanyId], [Id],
                    DATEDIFF(MINUTE, CAST('00:00:00' AS time), [StartTime]),
                    DATEDIFF(MINUTE, CAST('00:00:00' AS time), [EndTime]) + [EndDayOffset] * 1440
                FROM [Scheduling].[ShiftDefinitions] AS [s]
                WHERE NOT EXISTS (
                    SELECT 1 FROM [Scheduling].[ShiftSegments] AS [g]
                    WHERE [g].[CompanyId] = [s].[CompanyId] AND [g].[ShiftDefinitionId] = [s].[Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftSegments",
                schema: "Scheduling");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Scheduling",
                table: "ShiftDefinitions");

            migrationBuilder.DropColumn(
                name: "ShiftType",
                schema: "Scheduling",
                table: "ShiftDefinitions");
        }
    }
}
