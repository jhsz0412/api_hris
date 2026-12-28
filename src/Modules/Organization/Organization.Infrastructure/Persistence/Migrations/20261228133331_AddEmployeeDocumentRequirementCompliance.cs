using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeDocumentRequirementCompliance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowsExemption",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "DueWithinDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GracePeriodDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EmployeeDocumentRequirementExemptions",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeDocumentRequirementExemptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeDocumentRequirementExemptions_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeDocumentRequirementExemptions_EmployeeDocumentTypes_CompanyId_DocumentTypeId",
                        columns: x => new { x.CompanyId, x.DocumentTypeId },
                        principalSchema: "Organization",
                        principalTable: "EmployeeDocumentTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmployeeDocumentRequirementExemptions_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredEmploymentStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredEmploymentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredPositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentRequirementExemptions_CompanyId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentRequirementExemptions",
                columns: new[] { "CompanyId", "DocumentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentRequirementExemptions_CompanyId_EmployeeId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentRequirementExemptions",
                columns: new[] { "CompanyId", "EmployeeId", "DocumentTypeId" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentTypes_Departments_CompanyId_RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredDepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentTypes_EmploymentStatuses_CompanyId_RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredEmploymentStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentTypes_EmploymentTypes_CompanyId_RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredEmploymentTypeId" },
                principalSchema: "Organization",
                principalTable: "EmploymentTypes",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentTypes_Positions_CompanyId_RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "RequiredPositionId" },
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumns: new[] { "CompanyId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentTypes_Departments_CompanyId_RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentTypes_EmploymentStatuses_CompanyId_RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentTypes_EmploymentTypes_CompanyId_RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentTypes_Positions_CompanyId_RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropTable(
                name: "EmployeeDocumentRequirementExemptions",
                schema: "Organization");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "AllowsExemption",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "DueWithinDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "GracePeriodDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "RequiredDepartmentId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "RequiredEmploymentStatusId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "RequiredEmploymentTypeId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "RequiredPositionId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");
        }
    }
}
