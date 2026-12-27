using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialLeave : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Leave");

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                schema: "Leave",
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
                name: "CompanyWorkweeks",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Monday = table.Column<bool>(type: "bit", nullable: false),
                    Tuesday = table.Column<bool>(type: "bit", nullable: false),
                    Wednesday = table.Column<bool>(type: "bit", nullable: false),
                    Thursday = table.Column<bool>(type: "bit", nullable: false),
                    Friday = table.Column<bool>(type: "bit", nullable: false),
                    Saturday = table.Column<bool>(type: "bit", nullable: false),
                    Sunday = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyWorkweeks", x => x.CompanyId);
                    table.CheckConstraint("CK_CompanyWorkweeks_Days", "[Monday] = 1 OR [Tuesday] = 1 OR [Wednesday] = 1 OR [Thursday] = 1 OR [Friday] = 1 OR [Saturday] = 1 OR [Sunday] = 1");
                    table.ForeignKey(
                        name: "FK_CompanyWorkweeks_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaveHolidays",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveHolidays", x => x.Id);
                    table.CheckConstraint("CK_LeaveHolidays_Name", "LEN([Name]) > 0");
                    table.ForeignKey(
                        name: "FK_LeaveHolidays_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaveTypes",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsPaid = table.Column<bool>(type: "bit", nullable: false),
                    RequiresBalance = table.Column<bool>(type: "bit", nullable: false),
                    RequiresAttachment = table.Column<bool>(type: "bit", nullable: false),
                    MinimumNoticeDays = table.Column<int>(type: "int", nullable: false),
                    MaximumDaysPerRequest = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    DefaultEligible = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveTypes", x => x.Id);
                    table.UniqueConstraint("AK_LeaveTypes_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_LeaveTypes_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
                    table.CheckConstraint("CK_LeaveTypes_MaxDays", "[MaximumDaysPerRequest] IS NULL OR ([MaximumDaysPerRequest] > 0 AND [MaximumDaysPerRequest] <= 366)");
                    table.CheckConstraint("CK_LeaveTypes_Notice", "[MinimumNoticeDays] >= 0 AND [MinimumNoticeDays] <= 365");
                    table.ForeignKey(
                        name: "FK_LeaveTypes_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaveTypeEligibility",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsEligible = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveTypeEligibility", x => new { x.CompanyId, x.LeaveTypeId, x.EmploymentTypeId });
                    table.ForeignKey(
                        name: "FK_LeaveTypeEligibility_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveTypeEligibility_EmploymentTypes_CompanyId_EmploymentTypeId",
                        columns: x => new { x.CompanyId, x.EmploymentTypeId },
                        principalSchema: "Organization",
                        principalTable: "EmploymentTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_LeaveTypeEligibility_LeaveTypes_CompanyId_LeaveTypeId",
                        columns: x => new { x.CompanyId, x.LeaveTypeId },
                        principalSchema: "Leave",
                        principalTable: "LeaveTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveHolidays_CompanyId_Date",
                schema: "Leave",
                table: "LeaveHolidays",
                columns: new[] { "CompanyId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveTypeEligibility_CompanyId_EmploymentTypeId",
                schema: "Leave",
                table: "LeaveTypeEligibility",
                columns: new[] { "CompanyId", "EmploymentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveTypes_CompanyId_NormalizedCode",
                schema: "Leave",
                table: "LeaveTypes",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "CompanyWorkweeks",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveHolidays",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveTypeEligibility",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveTypes",
                schema: "Leave");
        }
    }
}
