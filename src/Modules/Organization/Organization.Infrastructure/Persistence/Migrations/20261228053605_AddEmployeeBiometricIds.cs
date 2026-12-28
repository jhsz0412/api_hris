using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeBiometricIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BiometricsId",
                schema: "Organization",
                table: "Employees",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EmployeeBiometricIdAssignments",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BiometricsId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeBiometricIdAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeBiometricIdAssignments_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeBiometricIdAssignments_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_BiometricsId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "BiometricsId" },
                unique: true,
                filter: "[BiometricsId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeBiometricIdAssignments_CompanyId_BiometricsId",
                schema: "Organization",
                table: "EmployeeBiometricIdAssignments",
                columns: new[] { "CompanyId", "BiometricsId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeBiometricIdAssignments_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeBiometricIdAssignments",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeBiometricIdAssignments_EmployeeId_AssignedAtUtc",
                schema: "Organization",
                table: "EmployeeBiometricIdAssignments",
                columns: new[] { "EmployeeId", "AssignedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeBiometricIdAssignments",
                schema: "Organization");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_BiometricsId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "BiometricsId",
                schema: "Organization",
                table: "Employees");
        }
    }
}
