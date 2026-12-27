using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LeavePeriods",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeavePeriods", x => x.Id);
                    table.UniqueConstraint("AK_LeavePeriods_CompanyId_LeaveTypeId_Id", x => new { x.CompanyId, x.LeaveTypeId, x.Id });
                    table.CheckConstraint("CK_LeavePeriods_Dates", "[StartDate] <= [EndDate]");
                    table.ForeignKey(
                        name: "FK_LeavePeriods_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeavePeriods_LeaveTypes_CompanyId_LeaveTypeId",
                        columns: x => new { x.CompanyId, x.LeaveTypeId },
                        principalSchema: "Leave",
                        principalTable: "LeaveTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "LeaveAccounts",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeavePeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedDays = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    AdjustedDays = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    ReservedDays = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    ConsumedDays = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveAccounts", x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId });
                    table.CheckConstraint("CK_LeaveAccounts_Amounts", "[GrantedDays] >= 0 AND [ReservedDays] >= 0 AND [ConsumedDays] >= 0 AND ([GrantedDays] + [AdjustedDays] - [ReservedDays] - [ConsumedDays]) >= 0");
                    table.ForeignKey(
                        name: "FK_LeaveAccounts_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveAccounts_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_LeaveAccounts_LeavePeriods_CompanyId_LeaveTypeId_LeavePeriodId",
                        columns: x => new { x.CompanyId, x.LeaveTypeId, x.LeavePeriodId },
                        principalSchema: "Leave",
                        principalTable: "LeavePeriods",
                        principalColumns: new[] { "CompanyId", "LeaveTypeId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "LeaveLedgerEntries",
                schema: "Leave",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeavePeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    GrantedDelta = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    AdjustedDelta = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    ReservedDelta = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    ConsumedDelta = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveLedgerEntries", x => x.Id);
                    table.CheckConstraint("CK_LeaveLedgerEntries_Delta", "[GrantedDelta] <> 0 OR [AdjustedDelta] <> 0 OR [ReservedDelta] <> 0 OR [ConsumedDelta] <> 0");
                    table.ForeignKey(
                        name: "FK_LeaveLedgerEntries_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveLedgerEntries_LeaveAccounts_CompanyId_EmployeeId_LeaveTypeId_LeavePeriodId",
                        columns: x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId },
                        principalSchema: "Leave",
                        principalTable: "LeaveAccounts",
                        principalColumns: new[] { "CompanyId", "EmployeeId", "LeaveTypeId", "LeavePeriodId" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveAccounts_CompanyId_EmployeeId",
                schema: "Leave",
                table: "LeaveAccounts",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveAccounts_CompanyId_LeavePeriodId",
                schema: "Leave",
                table: "LeaveAccounts",
                columns: new[] { "CompanyId", "LeavePeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveAccounts_CompanyId_LeaveTypeId_LeavePeriodId",
                schema: "Leave",
                table: "LeaveAccounts",
                columns: new[] { "CompanyId", "LeaveTypeId", "LeavePeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveLedgerEntries_CompanyId_EmployeeId_LeaveTypeId_LeavePeriodId_CreatedAtUtc",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                columns: new[] { "CompanyId", "EmployeeId", "LeaveTypeId", "LeavePeriodId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveLedgerEntries_CompanyId_IdempotencyKey",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                columns: new[] { "CompanyId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LeavePeriods_CompanyId_LeaveTypeId_StartDate",
                schema: "Leave",
                table: "LeavePeriods",
                columns: new[] { "CompanyId", "LeaveTypeId", "StartDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveLedgerEntries",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeaveAccounts",
                schema: "Leave");

            migrationBuilder.DropTable(
                name: "LeavePeriods",
                schema: "Leave");
        }
    }
}
