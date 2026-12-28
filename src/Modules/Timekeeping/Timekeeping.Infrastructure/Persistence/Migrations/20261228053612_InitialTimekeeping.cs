using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timekeeping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialTimekeeping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Timekeeping");

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                schema: "Timekeeping",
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
                name: "time_in_out",
                schema: "Timekeeping",
                columns: table => new
                {
                    company_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    source_system = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    source_instance = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    source_transaction_id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    id = table.Column<long>(type: "bigint", nullable: true),
                    emp_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    punch_time = table.Column<DateTime>(type: "datetime2", nullable: false),
                    punch_state = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    verify_type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    work_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    terminal_sn = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    terminal_alias = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    area_alias = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    upload_time = table.Column<DateTime>(type: "datetime2", nullable: true),
                    source_time_zone_id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    punch_time_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    imported_at_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    employee_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_in_out", x => new { x.company_id, x.source_system, x.source_instance, x.source_transaction_id });
                    table.ForeignKey(
                        name: "FK_time_in_out_Companies_company_id",
                        column: x => x.company_id,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_time_in_out_Employees_company_id_employee_id",
                        columns: x => new { x.company_id, x.employee_id },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_time_in_out_company_id_emp_code_punch_time",
                schema: "Timekeeping",
                table: "time_in_out",
                columns: new[] { "company_id", "emp_code", "punch_time" });

            migrationBuilder.CreateIndex(
                name: "IX_time_in_out_company_id_employee_id_punch_time_utc",
                schema: "Timekeeping",
                table: "time_in_out",
                columns: new[] { "company_id", "employee_id", "punch_time_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_time_in_out_company_id_punch_time",
                schema: "Timekeeping",
                table: "time_in_out",
                columns: new[] { "company_id", "punch_time" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs",
                schema: "Timekeeping");

            migrationBuilder.DropTable(
                name: "time_in_out",
                schema: "Timekeeping");
        }
    }
}
