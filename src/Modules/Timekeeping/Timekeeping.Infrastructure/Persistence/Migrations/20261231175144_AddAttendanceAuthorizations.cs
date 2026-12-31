using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timekeeping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceAuthorizations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Notes",
                schema: "Timekeeping",
                table: "AttendanceApplicationEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AttendanceAuthorizations",
                schema: "Timekeeping",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    From = table.Column<DateOnly>(type: "date", nullable: false),
                    To = table.Column<DateOnly>(type: "date", nullable: false),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceAuthorizations", x => new { x.CompanyId, x.ApplicationId });
                    table.ForeignKey(
                        name: "FK_AttendanceAuthorizations_AttendanceApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Timekeeping",
                        principalTable: "AttendanceApplications",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceAuthorizations_CompanyId_EmployeeId_From",
                schema: "Timekeeping",
                table: "AttendanceAuthorizations",
                columns: new[] { "CompanyId", "EmployeeId", "From" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceAuthorizations",
                schema: "Timekeeping");

            migrationBuilder.DropColumn(
                name: "Notes",
                schema: "Timekeeping",
                table: "AttendanceApplicationEvents");
        }
    }
}
