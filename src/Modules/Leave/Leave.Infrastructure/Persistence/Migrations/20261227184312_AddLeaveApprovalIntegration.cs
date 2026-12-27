using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveApprovalIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ApplicationId",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmissionError",
                schema: "Leave",
                table: "LeaveApplications",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "Leave",
                table: "LeaveApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LeaveSubmissionIntents",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeavePeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReservedDays = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveSubmissionIntents", x => new { x.CompanyId, x.Key });
                    table.ForeignKey(
                        name: "FK_LeaveSubmissionIntents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveSubmissionIntents_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "LeaveApprovalReceipts",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveApprovalReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_LeaveApprovalReceipts_LeaveSubmissionIntents_CompanyId_SubmissionKey",
                        columns: x => new { x.CompanyId, x.SubmissionKey },
                        principalSchema: "Leave",
                        principalTable: "LeaveSubmissionIntents",
                        principalColumns: new[] { "CompanyId", "Key" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveApprovalReceipts_CompanyId_SubmissionKey",
                schema: "Leave",
                table: "LeaveApprovalReceipts",
                columns: new[] { "CompanyId", "SubmissionKey" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveSubmissionIntents_CompanyId_ApplicationId",
                schema: "Leave",
                table: "LeaveSubmissionIntents",
                columns: new[] { "CompanyId", "ApplicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveSubmissionIntents_CompanyId_EmployeeId",
                schema: "Leave",
                table: "LeaveSubmissionIntents",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveSubmissionIntents_CompanyId_RequestId",
                schema: "Leave",
                table: "LeaveSubmissionIntents",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true,
                filter: "[RequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveSubmissionIntents_NextAttemptAtUtc_Key",
                schema: "Leave",
                table: "LeaveSubmissionIntents",
                columns: new[] { "NextAttemptAtUtc", "Key" },
                filter: "[FinishedAtUtc] IS NULL AND [RequestId] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveApprovalReceipts",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveSubmissionIntents",
                schema: "Leave");

            migrationBuilder.DropColumn(
                name: "ApplicationId",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "SubmissionError",
                schema: "Leave",
                table: "LeaveApplications");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "Leave",
                table: "LeaveApplications");
        }
    }
}
