using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonnelManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompleteContractDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPrimary",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "JobTitle",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Remarks",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SignedDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Terms",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "nvarchar(max)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmploymentContracts_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "EmploymentContractAttachments",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsRemoved = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentContractAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmploymentContractAttachments_EmploymentContracts_CompanyId_ContractId",
                        columns: x => new { x.CompanyId, x.ContractId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmploymentContracts",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "EmploymentContractVersions",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentContractVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmploymentContractVersions_EmploymentContracts_CompanyId_ContractId",
                        columns: x => new { x.CompanyId, x.ContractId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmploymentContracts",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_EmployeeId_IsPrimary_StartDate_EndDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "EmployeeId", "IsPrimary", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "PositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CompanyId_PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "PreviousContractId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContractAttachments_CompanyId_ContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContractAttachments",
                columns: new[] { "CompanyId", "ContractId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContractAttachments_CompanyId_StorageKey",
                schema: "PersonnelManagement",
                table: "EmploymentContractAttachments",
                columns: new[] { "CompanyId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContractVersions_CompanyId_ContractId_Version",
                schema: "PersonnelManagement",
                table: "EmploymentContractVersions",
                columns: new[] { "CompanyId", "ContractId", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentContracts_Departments_CompanyId_DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "DepartmentId" },
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentContracts_EmploymentContracts_CompanyId_PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "PreviousContractId" },
                principalSchema: "PersonnelManagement",
                principalTable: "EmploymentContracts",
                principalColumns: new[] { "CompanyId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_EmploymentContracts_Positions_CompanyId_PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                columns: new[] { "CompanyId", "PositionId" },
                principalSchema: "Organization",
                principalTable: "Positions",
                principalColumns: new[] { "CompanyId", "Id" });

            // Preserve old contracts as non-primary and establish their initial historical snapshot.
            migrationBuilder.Sql("""
                INSERT INTO [PersonnelManagement].[EmploymentContractVersions]
                    ([Id], [CompanyId], [ContractId], [Version], [SnapshotJson], [RecordedAtUtc], [RecordedByUserId])
                SELECT NEWID(), c.[CompanyId], c.[Id], c.[Version],
                    N'{"contract":' + (
                        SELECT c.[Id] AS id, c.[CompanyId] AS companyId, c.[ContractNumber] AS contractNumber,
                            c.[EmployeeId] AS employeeId, c.[ContractTypeId] AS contractTypeId,
                            c.[StartDate] AS startDate, c.[EndDate] AS endDate,
                            c.[ProbationStartDate] AS probationStartDate, c.[ProbationEndDate] AS probationEndDate,
                            c.[Notes] AS notes, c.[SignedDate] AS signedDate, c.[DepartmentId] AS departmentId,
                            c.[PositionId] AS positionId, c.[JobTitle] AS jobTitle, c.[Terms] AS terms,
                            c.[Remarks] AS remarks, c.[PreviousContractId] AS previousContractId,
                            c.[IsPrimary] AS isPrimary, c.[Version] AS version,
                            CASE c.[Status] WHEN 1 THEN 'Draft' WHEN 2 THEN 'PendingApproval'
                                WHEN 3 THEN 'Approved' WHEN 4 THEN 'Active' WHEN 5 THEN 'Rejected'
                                WHEN 6 THEN 'Completed' WHEN 7 THEN 'Terminated' WHEN 8 THEN 'Cancelled' END AS status
                        FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER
                    ) + N',"attachmentIds":[]}', SYSUTCDATETIME(), NULL
                FROM [PersonnelManagement].[EmploymentContracts] c;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentContracts_Departments_CompanyId_DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentContracts_EmploymentContracts_CompanyId_PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropForeignKey(
                name: "FK_EmploymentContracts_Positions_CompanyId_PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropTable(
                name: "EmploymentContractAttachments",
                schema: "PersonnelManagement");

            migrationBuilder.DropTable(
                name: "EmploymentContractVersions",
                schema: "PersonnelManagement");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmploymentContracts_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentContracts_CompanyId_DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentContracts_CompanyId_EmployeeId_IsPrimary_StartDate_EndDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentContracts_CompanyId_PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentContracts_CompanyId_PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "IsPrimary",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "JobTitle",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "PositionId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "PreviousContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "Remarks",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SignedDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "Terms",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");
        }
    }
}
