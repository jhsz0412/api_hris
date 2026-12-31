using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timekeeping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendanceApplications",
                schema: "Timekeeping",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    From = table.Column<DateOnly>(type: "date", nullable: false),
                    To = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EvidenceJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DetailsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SubmittedSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RetryAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancellationTarget = table.Column<int>(type: "int", nullable: true),
                    RoutingError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceApplications", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_AttendanceApplications_DateRange", "[From] <= [To]");
                    table.ForeignKey(
                        name: "FK_AttendanceApplications_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "AttendanceApplicationEvents",
                schema: "Timekeeping",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceApplicationEvents", x => new { x.CompanyId, x.ApplicationId, x.Version });
                    table.ForeignKey(
                        name: "FK_AttendanceApplicationEvents_AttendanceApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Timekeeping",
                        principalTable: "AttendanceApplications",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "AttendanceApprovalReceipts",
                schema: "Timekeeping",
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
                    table.PrimaryKey("PK_AttendanceApprovalReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_AttendanceApprovalReceipts_AttendanceApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Timekeeping",
                        principalTable: "AttendanceApplications",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceApplications_CompanyId_EmployeeId_From_To",
                schema: "Timekeeping",
                table: "AttendanceApplications",
                columns: new[] { "CompanyId", "EmployeeId", "From", "To" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceApplications_Status_RetryAtUtc",
                schema: "Timekeeping",
                table: "AttendanceApplications",
                columns: new[] { "Status", "RetryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceApprovalReceipts_CompanyId_ApplicationId",
                schema: "Timekeeping",
                table: "AttendanceApprovalReceipts",
                columns: new[] { "CompanyId", "ApplicationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceApplicationEvents",
                schema: "Timekeeping");

            migrationBuilder.DropTable(
                name: "AttendanceApprovalReceipts",
                schema: "Timekeeping");

            migrationBuilder.DropTable(
                name: "AttendanceApplications",
                schema: "Timekeeping");
        }
    }
}
