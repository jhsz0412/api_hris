using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveApplicationDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LeaveApplications",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeavePeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    HasExplicitDays = table.Column<bool>(type: "bit", nullable: false),
                    TotalDays = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveApplications", x => x.Id);
                    table.UniqueConstraint("AK_LeaveApplications_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_LeaveApplications_DatesAndDays", "[StartDate] <= [EndDate] AND [TotalDays] > 0");
                    table.ForeignKey(
                        name: "FK_LeaveApplications_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveApplications_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_LeaveApplications_LeavePeriods_CompanyId_LeaveTypeId_LeavePeriodId",
                        columns: x => new { x.CompanyId, x.LeaveTypeId, x.LeavePeriodId },
                        principalSchema: "Leave",
                        principalTable: "LeavePeriods",
                        principalColumns: new[] { "CompanyId", "LeaveTypeId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "LeaveApplicationDays",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Portion = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveApplicationDays", x => new { x.CompanyId, x.ApplicationId, x.Date });
                    table.CheckConstraint("CK_LeaveApplicationDays_Portion", "[Portion] IN (1, 3, 4)");
                    table.ForeignKey(
                        name: "FK_LeaveApplicationDays_LeaveApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Leave",
                        principalTable: "LeaveApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LeaveAttachments",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveAttachments", x => x.Id);
                    table.UniqueConstraint("AK_LeaveAttachments_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_LeaveAttachments_LeaveApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Leave",
                        principalTable: "LeaveApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LeaveAttachmentContents",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveAttachmentContents", x => new { x.CompanyId, x.AttachmentId });
                    table.ForeignKey(
                        name: "FK_LeaveAttachmentContents_LeaveAttachments_CompanyId_AttachmentId",
                        columns: x => new { x.CompanyId, x.AttachmentId },
                        principalSchema: "Leave",
                        principalTable: "LeaveAttachments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveApplications_CompanyId_AuthorUserId_CreatedAtUtc",
                schema: "Leave",
                table: "LeaveApplications",
                columns: new[] { "CompanyId", "AuthorUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveApplications_CompanyId_EmployeeId_Status_StartDate_EndDate",
                schema: "Leave",
                table: "LeaveApplications",
                columns: new[] { "CompanyId", "EmployeeId", "Status", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveApplications_CompanyId_LeaveTypeId_LeavePeriodId",
                schema: "Leave",
                table: "LeaveApplications",
                columns: new[] { "CompanyId", "LeaveTypeId", "LeavePeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveAttachments_CompanyId_ApplicationId",
                schema: "Leave",
                table: "LeaveAttachments",
                columns: new[] { "CompanyId", "ApplicationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveApplicationDays",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveAttachmentContents",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveAttachments",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveApplications",
                schema: "Leave");
        }
    }
}
