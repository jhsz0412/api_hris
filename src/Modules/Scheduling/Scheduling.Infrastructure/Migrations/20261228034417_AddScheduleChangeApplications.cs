using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleChangeApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmployeeScheduleDays_CompanyId_EmployeeId_Id",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                columns: new[] { "CompanyId", "EmployeeId", "Id" });

            migrationBuilder.CreateTable(
                name: "ScheduleChangeApplications",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OriginalRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProposedShiftRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HolidayWorkAuthorized = table.Column<bool>(type: "bit", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ApprovalStatus = table.Column<int>(type: "int", nullable: false),
                    ApplicationStatus = table.Column<int>(type: "int", nullable: false),
                    Conflict = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AppliedRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleChangeApplications", x => x.Id);
                    table.UniqueConstraint("AK_ScheduleChangeApplications_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_ScheduleChangeApplications_EmployeeScheduleDays_CompanyId_EmployeeId_OriginalRevisionId",
                        columns: x => new { x.CompanyId, x.EmployeeId, x.OriginalRevisionId },
                        principalSchema: "Scheduling",
                        principalTable: "EmployeeScheduleDays",
                        principalColumns: new[] { "CompanyId", "EmployeeId", "Id" });
                    table.ForeignKey(
                        name: "FK_ScheduleChangeApplications_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_ScheduleChangeApplications_ShiftDefinitions_CompanyId_ProposedShiftRevisionId",
                        columns: x => new { x.CompanyId, x.ProposedShiftRevisionId },
                        principalSchema: "Scheduling",
                        principalTable: "ShiftDefinitions",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "ScheduleChangeEvents",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Event = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Details = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleChangeEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScheduleChangeEvents_ScheduleChangeApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Scheduling",
                        principalTable: "ScheduleChangeApplications",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "ScheduleChangeReceipts",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleChangeReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_ScheduleChangeReceipts_ScheduleChangeApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Scheduling",
                        principalTable: "ScheduleChangeApplications",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeApplications_ApprovalStatus_NextAttemptAtUtc",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                columns: new[] { "ApprovalStatus", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeApplications_CompanyId_EmployeeId_OriginalRevisionId",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                columns: new[] { "CompanyId", "EmployeeId", "OriginalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeApplications_CompanyId_EmployeeId_WorkDate",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                columns: new[] { "CompanyId", "EmployeeId", "WorkDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeApplications_CompanyId_ProposedShiftRevisionId",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                columns: new[] { "CompanyId", "ProposedShiftRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeApplications_CompanyId_SubmissionKey",
                schema: "Scheduling",
                table: "ScheduleChangeApplications",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true,
                filter: "[SubmissionKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeEvents_CompanyId_ApplicationId",
                schema: "Scheduling",
                table: "ScheduleChangeEvents",
                columns: new[] { "CompanyId", "ApplicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleChangeReceipts_CompanyId_ApplicationId",
                schema: "Scheduling",
                table: "ScheduleChangeReceipts",
                columns: new[] { "CompanyId", "ApplicationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScheduleChangeEvents",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "ScheduleChangeReceipts",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "ScheduleChangeApplications",
                schema: "Scheduling");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmployeeScheduleDays_CompanyId_EmployeeId_Id",
                schema: "Scheduling",
                table: "EmployeeScheduleDays");
        }
    }
}
