using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCodeOfConduct : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConductPolicies",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CurrentVersion = table.Column<int>(type: "int", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConductPolicies", x => x.Id);
                    table.UniqueConstraint("AK_ConductPolicies_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ConductPolicies_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
                    table.ForeignKey(
                        name: "FK_ConductPolicies_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ViolationCategories",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeverityLevelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ViolationCategories", x => x.Id);
                    table.UniqueConstraint("AK_ViolationCategories_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ViolationCategories_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
                    table.ForeignKey(
                        name: "FK_ViolationCategories_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ConductPolicyVersions",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PolicyText = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConductPolicyVersions", x => x.Id);
                    table.UniqueConstraint("AK_ConductPolicyVersions_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ConductPolicyVersions_Title", "LEN([Title]) > 0");
                    table.ForeignKey(
                        name: "FK_ConductPolicyVersions_ConductPolicies_CompanyId_PolicyId",
                        columns: x => new { x.CompanyId, x.PolicyId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "ConductPolicies",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "PolicyOffenses",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ViolationCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SeverityLevelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecommendedSanctionTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PolicyOffenses", x => x.Id);
                    table.CheckConstraint("CK_PolicyOffenses_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
                    table.CheckConstraint("CK_PolicyOffenses_Dates", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
                    table.ForeignKey(
                        name: "FK_PolicyOffenses_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PolicyOffenses_ViolationCategories_CompanyId_ViolationCategoryId",
                        columns: x => new { x.CompanyId, x.ViolationCategoryId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "ViolationCategories",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConductPolicies_CompanyId_NormalizedCode",
                schema: "EmployeeRelations",
                table: "ConductPolicies",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConductPolicies_CompanyId_Status_EffectiveFrom",
                schema: "EmployeeRelations",
                table: "ConductPolicies",
                columns: new[] { "CompanyId", "Status", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_ConductPolicyVersions_CompanyId_PolicyId_Version",
                schema: "EmployeeRelations",
                table: "ConductPolicyVersions",
                columns: new[] { "CompanyId", "PolicyId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PolicyOffenses_CompanyId_NormalizedCode",
                schema: "EmployeeRelations",
                table: "PolicyOffenses",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PolicyOffenses_CompanyId_ViolationCategoryId_IsActive_EffectiveFrom",
                schema: "EmployeeRelations",
                table: "PolicyOffenses",
                columns: new[] { "CompanyId", "ViolationCategoryId", "IsActive", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_ViolationCategories_CompanyId_IsActive",
                schema: "EmployeeRelations",
                table: "ViolationCategories",
                columns: new[] { "CompanyId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_ViolationCategories_CompanyId_NormalizedCode",
                schema: "EmployeeRelations",
                table: "ViolationCategories",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConductPolicyVersions",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "PolicyOffenses",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "ConductPolicies",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "ViolationCategories",
                schema: "EmployeeRelations");
        }
    }
}
