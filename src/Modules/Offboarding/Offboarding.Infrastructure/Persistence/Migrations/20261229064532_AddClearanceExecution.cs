using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Offboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClearanceExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cases_CompanyId_EmployeeId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_CompanyId_Source_SourceId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.AddColumn<DateTime>(
                name: "AccessCompletedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledByUserId",
                schema: "offboarding",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClosedByUserId",
                schema: "offboarding",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosureRemarks",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractsCompletedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExecutedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExecutedByUserId",
                schema: "offboarding",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExecutionAttempts",
                schema: "offboarding",
                table: "Cases",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExecutionLastError",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExecutionReference",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExecutionStartedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinalPayNotes",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinalPayReference",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FinalPayStatus",
                schema: "offboarding",
                table: "Cases",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalPayUpdatedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FinalPayUpdatedByUserId",
                schema: "offboarding",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaveCompletedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewRemarks",
                schema: "offboarding",
                table: "Cases",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedByUserId",
                schema: "offboarding",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SchedulingCompletedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SeparationCompletedAtUtc",
                schema: "offboarding",
                table: "Cases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Obligations",
                schema: "offboarding",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    ReferenceKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    InitiatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InitiatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionRemarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Obligations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Obligations_Cases_CompanyId_CaseId",
                        columns: x => new { x.CompanyId, x.CaseId },
                        principalSchema: "offboarding",
                        principalTable: "Cases",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CompanyId_EmployeeId",
                schema: "offboarding",
                table: "Cases",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true,
                filter: "[Status] <> 3");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CompanyId_Source_SourceId",
                schema: "offboarding",
                table: "Cases",
                columns: new[] { "CompanyId", "Source", "SourceId" },
                unique: true,
                filter: "[SourceId] IS NOT NULL AND [Status] <> 3");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CompanyId_Status_EffectiveDate",
                schema: "offboarding",
                table: "Cases",
                columns: new[] { "CompanyId", "Status", "EffectiveDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Obligations_CompanyId_CaseId_Kind_ReferenceKey",
                schema: "offboarding",
                table: "Obligations",
                columns: new[] { "CompanyId", "CaseId", "Kind", "ReferenceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Obligations_CompanyId_CaseId_Status",
                schema: "offboarding",
                table: "Obligations",
                columns: new[] { "CompanyId", "CaseId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Obligations",
                schema: "offboarding");

            migrationBuilder.DropIndex(
                name: "IX_Cases_CompanyId_EmployeeId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_CompanyId_Source_SourceId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_CompanyId_Status_EffectiveDate",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "AccessCompletedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "CancelledByUserId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ClosedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ClosedByUserId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ClosureRemarks",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ContractsCompletedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutedByUserId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutionAttempts",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutionLastError",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutionReference",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ExecutionStartedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FinalPayNotes",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FinalPayReference",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FinalPayStatus",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FinalPayUpdatedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FinalPayUpdatedByUserId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "LeaveCompletedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ReviewRemarks",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ReviewedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "SchedulingCompletedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "SeparationCompletedAtUtc",
                schema: "offboarding",
                table: "Cases");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CompanyId_EmployeeId",
                schema: "offboarding",
                table: "Cases",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CompanyId_Source_SourceId",
                schema: "offboarding",
                table: "Cases",
                columns: new[] { "CompanyId", "Source", "SourceId" },
                unique: true,
                filter: "[SourceId] IS NOT NULL");
        }
    }
}
