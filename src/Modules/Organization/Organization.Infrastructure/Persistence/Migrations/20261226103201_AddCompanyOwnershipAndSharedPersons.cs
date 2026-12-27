using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyOwnershipAndSharedPersons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DepartmentPositions_Departments_DepartmentId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropForeignKey(
                name: "FK_DepartmentPositions_Positions_PositionId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Employees_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAddresses_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Departments_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Employees_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_EmploymentTypes_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Positions_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeContactInformations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocuments_EmployeeDocumentTypes_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocuments_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentVersions_EmployeeDocuments_DocumentId",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEducations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEligibilities_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmergencyContacts_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeFamilyMembers_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeLicenses_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeePersonalInformations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeReferences_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Departments_DepartmentId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Employees_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_EmploymentStatuses_EmploymentStatusId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_EmploymentTypes_EmploymentTypeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Positions_PositionId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_SeparationReasons_SeparationReasonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_WorkLocations_WorkLocationId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeSkills_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeTrainings_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeWorkExperiences_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropIndex(
                name: "IX_WorkLocations_Name",
                schema: "Organization",
                table: "WorkLocations");

            migrationBuilder.DropIndex(
                name: "IX_SeparationReasons_Name",
                schema: "Organization",
                table: "SeparationReasons");

            migrationBuilder.DropIndex(
                name: "IX_Positions_NormalizedCode",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropIndex(
                name: "IX_Positions_Title",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentTypes_Name",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatusTransitions_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatuses_Name",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatuses_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeSkills_Employee_Name",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropIndex(
                name: "IX_Employees_DepartmentId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_EmploymentStatusId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_EmploymentTypeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_NormalizedEmployeeNumber",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_PositionId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_SeparationReasonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_WorkLocationId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeLicenses_Employee_Number",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type_Number",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeFamilyMembers_Spouse",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentVersions_DocumentId_VersionNumber",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentVersions_StorageKey",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_Name",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocuments_StorageKey",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_EmployeeId_EffectiveFrom",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeAssignments_Current",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAddresses_EmployeeId_AddressType",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropIndex(
                name: "IX_Departments_Name",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_NormalizedCode",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentPositions_DepartmentId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "WorkLocations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "SeparationReasons",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "Positions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeWorkExperiences",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeTrainings",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeSkills",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "Employees",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "PersonId",
                schema: "Organization",
                table: "Employees",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeReferences",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeePersonalInformations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeLicenses",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEligibilities",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEducations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocuments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeContactInformations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeAssignments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<bool>(
                name: "IsPrimary",
                schema: "Organization",
                table: "EmployeeAssignments",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeAddresses",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "Departments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "DepartmentPositions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Organization",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_WorkLocations_CompanyId_Id",
                schema: "Organization",
                table: "WorkLocations",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SeparationReasons_CompanyId_Id",
                schema: "Organization",
                table: "SeparationReasons",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Positions_CompanyId_Id",
                schema: "Organization",
                table: "Positions",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmploymentTypes_CompanyId_Id",
                schema: "Organization",
                table: "EmploymentTypes",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmploymentStatuses_CompanyId_Id",
                schema: "Organization",
                table: "EmploymentStatuses",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Employees_CompanyId_Id",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmployeeDocumentTypes_CompanyId_Id",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmployeeDocuments_CompanyId_Id",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Departments_CompanyId_Id",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "Companies",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NormalizedCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    LegalName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Country = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    TimeZone = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Persons",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Persons", x => x.Id);
                });

            // Existing Employee IDs remain stable company-employment IDs. Each legacy employee
            // receives its own Person key; future authorized concurrent employment reuses that key.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM [Organization].[Companies] WHERE [Id] = '11111111-1111-1111-1111-111111111111')
                INSERT INTO [Organization].[Companies]
                    ([Id], [Code], [NormalizedCode], [LegalName], [DisplayName], [Country], [Currency], [TimeZone], [IsActive], [CreatedAtUtc])
                VALUES ('11111111-1111-1111-1111-111111111111', 'DEFAULT', 'DEFAULT', 'Default Company', 'Default Company', 'PH', 'PHP', 'Asia/Manila', 1, SYSUTCDATETIME());
                INSERT INTO [Organization].[Persons] ([Id], [CreatedAtUtc], [CreatedByUserId])
                    SELECT e.[Id], e.[CreatedAtUtc], e.[CreatedByUserId] FROM [Organization].[Employees] e
                    WHERE NOT EXISTS (SELECT 1 FROM [Organization].[Persons] p WHERE p.[Id] = e.[Id]);
                UPDATE [Organization].[Employees] SET [PersonId] = [Id];
                UPDATE [Organization].[AuditLogs] SET [CompanyId] = '11111111-1111-1111-1111-111111111111' WHERE [CompanyId] IS NULL;
                """);
            migrationBuilder.CreateIndex(
                name: "IX_WorkLocations_CompanyId_Name",
                schema: "Organization",
                table: "WorkLocations",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationReasons_CompanyId_Name",
                schema: "Organization",
                table: "SeparationReasons",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Positions_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "Positions",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Positions_CompanyId_Title",
                schema: "Organization",
                table: "Positions",
                columns: new[] { "CompanyId", "Title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentTypes_CompanyId_Name",
                schema: "Organization",
                table: "EmploymentTypes",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentTypes_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatusTransitions_CompanyId_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                columns: new[] { "CompanyId", "FromStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatusTransitions_CompanyId_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                columns: new[] { "CompanyId", "ToStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatuses_CompanyId_Name",
                schema: "Organization",
                table: "EmploymentStatuses",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatuses_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeWorkExperiences_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeTrainings_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeSkills_Employee_Name",
                schema: "Organization",
                table: "EmployeeSkills",
                columns: new[] { "CompanyId", "EmployeeId", "SkillName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_DepartmentId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_EmploymentStatusId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "EmploymentStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "EmploymentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_NormalizedEmployeeNumber",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "NormalizedEmployeeNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_PositionId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "PositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "ReportsToEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_SeparationReasonId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "SeparationReasonId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_CompanyId_WorkLocationId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "WorkLocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Employees_PersonId",
                schema: "Organization",
                table: "Employees",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeReferences_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeePersonalInformations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeLicenses_Employee_Number",
                schema: "Organization",
                table: "EmployeeLicenses",
                columns: new[] { "CompanyId", "EmployeeId", "LicenseNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                columns: new[] { "CompanyId", "EmployeeId", "IdType" },
                unique: true,
                filter: "[IdType] <> N'Other'");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type_Number",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                columns: new[] { "CompanyId", "EmployeeId", "IdType", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeFamilyMembers_Spouse",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true,
                filter: "[Relationship] = N'Spouse'");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "NewStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "PreviousStatusId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmergencyContacts_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEligibilities_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEducations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentVersions_CompanyId_DocumentId_VersionNumber",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                columns: new[] { "CompanyId", "DocumentId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentVersions_CompanyId_StorageKey",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                columns: new[] { "CompanyId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_Name",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocuments_CompanyId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "DocumentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocuments_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocuments_CompanyId_StorageKey",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeContactInformations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_CompanyId_EmployeeId_DepartmentId_PositionId_EffectiveFrom",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "EmployeeId", "DepartmentId", "PositionId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "EmploymentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_CompanyId_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "PositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_CompanyId_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "SupervisorEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeAssignments_Current",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true,
                filter: "[EffectiveTo] IS NULL AND [IsPrimary] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAddresses_CompanyId_EmployeeId_AddressType",
                schema: "Organization",
                table: "EmployeeAddresses",
                columns: new[] { "CompanyId", "EmployeeId", "AddressType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CompanyId_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "DepartmentHeadEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CompanyId_Name",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "NormalizedCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CompanyId_ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "ParentDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentPositions_CompanyId_DepartmentId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "CompanyId", "DepartmentId", "PositionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentPositions_CompanyId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "CompanyId", "PositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Companies_NormalizedCode",
                schema: "Organization",
                table: "Companies",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DepartmentPositions_Companies_CompanyId",
                schema: "Organization",
                table: "DepartmentPositions",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_DepartmentPositions_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "CompanyId", "DepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_DepartmentPositions_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "CompanyId", "PositionId" },
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Companies_CompanyId",
                schema: "Organization",
                table: "Departments",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Departments_CompanyId_ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "ParentDepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Employees_CompanyId_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                columns: new[] { "CompanyId", "DepartmentHeadEmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAddresses_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeAddresses",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAddresses_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeAddresses",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "DepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Employees_CompanyId_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "SupervisorEmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_EmploymentTypes_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "EmploymentTypeId" },
                principalSchema: "Organization",
                principalTable: "EmploymentTypes",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "CompanyId", "PositionId" },
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeContactInformations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeContactInformations",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeContactInformations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocuments_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocuments",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocuments_EmployeeDocumentTypes_CompanyId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "DocumentTypeId" },
                principalSchema: "Organization",
                principalTable: "EmployeeDocumentTypes",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocuments_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentTypes_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentVersions_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentVersions_EmployeeDocuments_CompanyId_DocumentId",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                columns: new[] { "CompanyId", "DocumentId" },
                principalSchema: "Organization",
                principalTable: "EmployeeDocuments",
                principalColumns: new[] { "CompanyId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEducations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEducations",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEducations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEligibilities_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEligibilities",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEligibilities_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmergencyContacts_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmergencyContacts_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_CompanyId_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "NewStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_CompanyId_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "CompanyId", "PreviousStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeFamilyMembers_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeFamilyMembers_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeLicenses_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeLicenses",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeLicenses_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeLicenses",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeePersonalInformations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeePersonalInformations",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeePersonalInformations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeReferences_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeReferences",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeReferences_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Companies_CompanyId",
                schema: "Organization",
                table: "Employees",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "DepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Employees_CompanyId_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "ReportsToEmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_EmploymentStatuses_CompanyId_EmploymentStatusId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "EmploymentStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_EmploymentTypes_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "EmploymentTypeId" },
                principalSchema: "Organization",
                principalTable: "EmploymentTypes",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Persons_PersonId",
                schema: "Organization",
                table: "Employees",
                column: "PersonId",
                principalSchema: "Organization",
                principalTable: "Persons",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "PositionId" },
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_SeparationReasons_CompanyId_SeparationReasonId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "SeparationReasonId" },
                principalSchema: "Organization",
                principalTable: "SeparationReasons",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_WorkLocations_CompanyId_WorkLocationId",
                schema: "Organization",
                table: "Employees",
                columns: new[] { "CompanyId", "WorkLocationId" },
                principalSchema: "Organization",
                principalTable: "WorkLocations",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeSkills_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeSkills",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeSkills_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeSkills",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeTrainings_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeTrainings",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeTrainings_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeWorkExperiences_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeWorkExperiences",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeWorkExperiences_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences",
                columns: new[] { "CompanyId", "EmployeeId" },
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatuses_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentStatuses",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatusTransitions_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_CompanyId_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                columns: new[] { "CompanyId", "FromStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_CompanyId_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                columns: new[] { "CompanyId", "ToStatusId" },
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentTypes_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentTypes",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Positions_Companies_CompanyId",
                schema: "Organization",
                table: "Positions",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_SeparationReasons_Companies_CompanyId",
                schema: "Organization",
                table: "SeparationReasons",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkLocations_Companies_CompanyId",
                schema: "Organization",
                table: "WorkLocations",
                column: "CompanyId",
                principalSchema: "Organization",
                principalTable: "Companies",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DepartmentPositions_Companies_CompanyId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropForeignKey(
                name: "FK_DepartmentPositions_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropForeignKey(
                name: "FK_DepartmentPositions_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Companies_CompanyId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Departments_CompanyId_ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Employees_CompanyId_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAddresses_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAddresses_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Employees_CompanyId_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_EmploymentTypes_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeAssignments_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeContactInformations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeContactInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeContactInformations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocuments_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocuments_EmployeeDocumentTypes_CompanyId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocuments_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentTypes_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentVersions_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeDocumentVersions_EmployeeDocuments_CompanyId_DocumentId",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEducations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEducations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEducations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEligibilities_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEligibilities");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEligibilities_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmergencyContacts_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmergencyContacts_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_CompanyId_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_CompanyId_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeFamilyMembers_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeFamilyMembers_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeLicenses_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeLicenses_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeePersonalInformations_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeePersonalInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeePersonalInformations_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeReferences_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeReferences");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeReferences_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Companies_CompanyId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Departments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Employees_CompanyId_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_EmploymentStatuses_CompanyId_EmploymentStatusId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_EmploymentTypes_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Persons_PersonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Positions_CompanyId_PositionId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_SeparationReasons_CompanyId_SeparationReasonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_WorkLocations_CompanyId_WorkLocationId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeSkills_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeSkills_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeTrainings_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeTrainings");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeTrainings_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeWorkExperiences_Companies_CompanyId",
                schema: "Organization",
                table: "EmployeeWorkExperiences");

            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeWorkExperiences_Employees_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatuses_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatusTransitions_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_CompanyId_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_CompanyId_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentTypes_Companies_CompanyId",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropForeignKey(
                name: "FK_Positions_Companies_CompanyId",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropForeignKey(
                name: "FK_SeparationReasons_Companies_CompanyId",
                schema: "Organization",
                table: "SeparationReasons");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkLocations_Companies_CompanyId",
                schema: "Organization",
                table: "WorkLocations");

            migrationBuilder.DropTable(
                name: "Companies",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Persons",
                schema: "Organization");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_WorkLocations_CompanyId_Id",
                schema: "Organization",
                table: "WorkLocations");

            migrationBuilder.DropIndex(
                name: "IX_WorkLocations_CompanyId_Name",
                schema: "Organization",
                table: "WorkLocations");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SeparationReasons_CompanyId_Id",
                schema: "Organization",
                table: "SeparationReasons");

            migrationBuilder.DropIndex(
                name: "IX_SeparationReasons_CompanyId_Name",
                schema: "Organization",
                table: "SeparationReasons");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Positions_CompanyId_Id",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropIndex(
                name: "IX_Positions_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropIndex(
                name: "IX_Positions_CompanyId_Title",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmploymentTypes_CompanyId_Id",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentTypes_CompanyId_Name",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentTypes_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatusTransitions_CompanyId_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatusTransitions_CompanyId_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmploymentStatuses_CompanyId_Id",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatuses_CompanyId_Name",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatuses_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeWorkExperiences_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeTrainings_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeSkills_Employee_Name",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Employees_CompanyId_Id",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_DepartmentId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_EmploymentStatusId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_NormalizedEmployeeNumber",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_PositionId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_SeparationReasonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_CompanyId_WorkLocationId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_PersonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeReferences_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences");

            migrationBuilder.DropIndex(
                name: "IX_EmployeePersonalInformations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeLicenses_Employee_Number",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type_Number",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeFamilyMembers_Spouse",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEmploymentHistories_CompanyId_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEmergencyContacts_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEligibilities_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeEducations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentVersions_CompanyId_DocumentId_VersionNumber",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentVersions_CompanyId_StorageKey",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmployeeDocumentTypes_CompanyId_Id",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_Name",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentTypes_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmployeeDocuments_CompanyId_Id",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocuments_CompanyId_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocuments_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocuments_CompanyId_StorageKey",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeContactInformations_CompanyId_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_CompanyId_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_CompanyId_EmployeeId_DepartmentId_PositionId_EffectiveFrom",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_CompanyId_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_CompanyId_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAssignments_CompanyId_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "UX_EmployeeAssignments_Current",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeAddresses_CompanyId_EmployeeId_AddressType",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Departments_CompanyId_Id",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_CompanyId_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_CompanyId_Name",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_CompanyId_NormalizedCode",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_CompanyId_ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentPositions_CompanyId_DepartmentId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentPositions_CompanyId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "WorkLocations");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "SeparationReasons");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentStatusTransitions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeWorkExperiences");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeTrainings");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeSkills");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "PersonId",
                schema: "Organization",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeReferences");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeePersonalInformations");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeLicenses");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeFamilyMembers");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEligibilities");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeEducations");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeContactInformations");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropColumn(
                name: "IsPrimary",
                schema: "Organization",
                table: "EmployeeAssignments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "EmployeeAddresses");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "DepartmentPositions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Organization",
                table: "AuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_WorkLocations_Name",
                schema: "Organization",
                table: "WorkLocations",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeparationReasons_Name",
                schema: "Organization",
                table: "SeparationReasons",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Positions_NormalizedCode",
                schema: "Organization",
                table: "Positions",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Positions_Title",
                schema: "Organization",
                table: "Positions",
                column: "Title",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentTypes_Name",
                schema: "Organization",
                table: "EmploymentTypes",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatusTransitions_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                column: "ToStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatuses_Name",
                schema: "Organization",
                table: "EmploymentStatuses",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatuses_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeSkills_Employee_Name",
                schema: "Organization",
                table: "EmployeeSkills",
                columns: new[] { "EmployeeId", "SkillName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_DepartmentId",
                schema: "Organization",
                table: "Employees",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_EmploymentStatusId",
                schema: "Organization",
                table: "Employees",
                column: "EmploymentStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_EmploymentTypeId",
                schema: "Organization",
                table: "Employees",
                column: "EmploymentTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_NormalizedEmployeeNumber",
                schema: "Organization",
                table: "Employees",
                column: "NormalizedEmployeeNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_PositionId",
                schema: "Organization",
                table: "Employees",
                column: "PositionId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees",
                column: "ReportsToEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_SeparationReasonId",
                schema: "Organization",
                table: "Employees",
                column: "SeparationReasonId");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_WorkLocationId",
                schema: "Organization",
                table: "Employees",
                column: "WorkLocationId");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeLicenses_Employee_Number",
                schema: "Organization",
                table: "EmployeeLicenses",
                columns: new[] { "EmployeeId", "LicenseNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                columns: new[] { "EmployeeId", "IdType" },
                unique: true,
                filter: "[IdType] <> N'Other'");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeGovernmentIdentifications_Employee_Type_Number",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                columns: new[] { "EmployeeId", "IdType", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeFamilyMembers_Spouse",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                column: "EmployeeId",
                unique: true,
                filter: "[Relationship] = N'Spouse'");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentVersions_DocumentId_VersionNumber",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                columns: new[] { "DocumentId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentVersions_StorageKey",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_Name",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocuments_StorageKey",
                schema: "Organization",
                table: "EmployeeDocuments",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_EmployeeId_EffectiveFrom",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "EmployeeId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "SupervisorEmployeeId");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeAssignments_Current",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "EmployeeId",
                unique: true,
                filter: "[EffectiveTo] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAddresses_EmployeeId_AddressType",
                schema: "Organization",
                table: "EmployeeAddresses",
                columns: new[] { "EmployeeId", "AddressType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_Name",
                schema: "Organization",
                table: "Departments",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_NormalizedCode",
                schema: "Organization",
                table: "Departments",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentPositions_DepartmentId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "DepartmentId", "PositionId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DepartmentPositions_Departments_DepartmentId",
                schema: "Organization",
                table: "DepartmentPositions",
                column: "DepartmentId",
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_DepartmentPositions_Positions_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                column: "PositionId",
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                column: "ParentDepartmentId",
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Employees_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                column: "DepartmentHeadEmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAddresses_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeAddresses",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Departments_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "DepartmentId",
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Employees_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "SupervisorEmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_EmploymentTypes_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "EmploymentTypeId",
                principalSchema: "Organization",
                principalTable: "EmploymentTypes",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeAssignments_Positions_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "PositionId",
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeContactInformations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeContactInformations",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocuments_EmployeeDocumentTypes_DocumentTypeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                column: "DocumentTypeId",
                principalSchema: "Organization",
                principalTable: "EmployeeDocumentTypes",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocuments_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeDocuments",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeDocumentVersions_EmployeeDocuments_DocumentId",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                column: "DocumentId",
                principalSchema: "Organization",
                principalTable: "EmployeeDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEducations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEducations",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEligibilities_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEligibilities",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmergencyContacts_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmergencyContacts",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "NewStatusId",
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "PreviousStatusId",
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeFamilyMembers_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeFamilyMembers",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeGovernmentIdentifications_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeGovernmentIdentifications",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeLicenses_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeLicenses",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeePersonalInformations_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeePersonalInformations",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeReferences_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeReferences",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Departments_DepartmentId",
                schema: "Organization",
                table: "Employees",
                column: "DepartmentId",
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Employees_ReportsToEmployeeId",
                schema: "Organization",
                table: "Employees",
                column: "ReportsToEmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_EmploymentStatuses_EmploymentStatusId",
                schema: "Organization",
                table: "Employees",
                column: "EmploymentStatusId",
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_EmploymentTypes_EmploymentTypeId",
                schema: "Organization",
                table: "Employees",
                column: "EmploymentTypeId",
                principalSchema: "Organization",
                principalTable: "EmploymentTypes",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Positions_PositionId",
                schema: "Organization",
                table: "Employees",
                column: "PositionId",
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_SeparationReasons_SeparationReasonId",
                schema: "Organization",
                table: "Employees",
                column: "SeparationReasonId",
                principalSchema: "Organization",
                principalTable: "SeparationReasons",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_WorkLocations_WorkLocationId",
                schema: "Organization",
                table: "Employees",
                column: "WorkLocationId",
                principalSchema: "Organization",
                principalTable: "WorkLocations",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeSkills_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeSkills",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeTrainings_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeTrainings",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeWorkExperiences_Employees_EmployeeId",
                schema: "Organization",
                table: "EmployeeWorkExperiences",
                column: "EmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_FromStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                column: "FromStatusId",
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentStatusTransitions_EmploymentStatuses_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                column: "ToStatusId",
                principalSchema: "Organization",
                principalTable: "EmploymentStatuses",
                principalColumn: "Id");
        }
    }
}
