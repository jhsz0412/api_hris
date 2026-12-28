using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonnelManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmploymentContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_ContractTypes_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "ContractTypes",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "EmploymentContracts",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedContractNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProbationStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProbationEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentContracts", x => x.Id);
                    table.CheckConstraint("CK_EmploymentContracts_ContractNumber", "LEN([ContractNumber]) > 0");
                    table.CheckConstraint("CK_EmploymentContracts_Dates", "([EndDate] IS NULL OR [EndDate] >= [StartDate]) AND (([ProbationStartDate] IS NULL AND [ProbationEndDate] IS NULL) OR ([ProbationStartDate] IS NOT NULL AND [ProbationEndDate] IS NOT NULL AND [ProbationStartDate] >= [StartDate] AND [ProbationEndDate] >= [ProbationStartDate] AND ([EndDate] IS NULL OR [ProbationEndDate] <= [EndDate])))");
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_ContractTypes_CompanyId_ContractTypeId",
                        columns: x => new { x.CompanyId, x.ContractTypeId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "ContractTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_ContractTypeId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "ContractTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_EmployeeId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_NormalizedContractNumber",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "NormalizedContractNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_Status",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmploymentContracts",
                schema: "PersonnelManagement");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ContractTypes_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "ContractTypes");
        }
    }
}
