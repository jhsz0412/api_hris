using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Offboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClearanceTaskActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Category",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Remarks",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolvedAtUtc",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResolvedByUserId",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleDepartmentId",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                schema: "offboarding",
                table: "ClearanceTasks",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ChangeSequence",
                schema: "offboarding",
                table: "Cases",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ClearanceHistory",
                schema: "offboarding",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClearanceHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClearanceHistory_Cases_CompanyId_CaseId",
                        columns: x => new { x.CompanyId, x.CaseId },
                        principalSchema: "offboarding",
                        principalTable: "Cases",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClearanceHistory_CompanyId_CaseId_AtUtc",
                schema: "offboarding",
                table: "ClearanceHistory",
                columns: new[] { "CompanyId", "CaseId", "AtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClearanceHistory",
                schema: "offboarding");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "Remarks",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "ResolvedByUserId",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "ResponsibleDepartmentId",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "offboarding",
                table: "ClearanceTasks");

            migrationBuilder.DropColumn(
                name: "ChangeSequence",
                schema: "offboarding",
                table: "Cases");
        }
    }
}
