using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IncidentReports",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedReportNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ReporterEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IncidentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IncidentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    AllegedViolations = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    EvidenceRemarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AssessmentRemarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    DismissalReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ConvertedCaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AssessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentReports", x => x.Id);
                    table.UniqueConstraint("AK_IncidentReports_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_IncidentReports_LocationDescription", "LEN([Location]) > 0 AND LEN([Description]) > 0");
                    table.CheckConstraint("CK_IncidentReports_Number", "LEN([ReportNumber]) > 0");
                    table.ForeignKey(
                        name: "FK_IncidentReports_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "IncidentAttachments",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IncidentReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsRemoved = table.Column<bool>(type: "bit", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentAttachments_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IncidentAttachments_IncidentReports_CompanyId_IncidentReportId",
                        columns: x => new { x.CompanyId, x.IncidentReportId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "IncidentReports",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "IncidentParticipants",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IncidentReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<int>(type: "int", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentParticipants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentParticipants_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IncidentParticipants_IncidentReports_CompanyId_IncidentReportId",
                        columns: x => new { x.CompanyId, x.IncidentReportId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "IncidentReports",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "IncidentWitnesses",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IncidentReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContactDetails = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentWitnesses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentWitnesses_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IncidentWitnesses_IncidentReports_CompanyId_IncidentReportId",
                        columns: x => new { x.CompanyId, x.IncidentReportId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "IncidentReports",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentAttachments_CompanyId_IncidentReportId_IsRemoved",
                schema: "EmployeeRelations",
                table: "IncidentAttachments",
                columns: new[] { "CompanyId", "IncidentReportId", "IsRemoved" });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentParticipants_CompanyId_IncidentReportId_EmployeeId_Role",
                schema: "EmployeeRelations",
                table: "IncidentParticipants",
                columns: new[] { "CompanyId", "IncidentReportId", "EmployeeId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncidentReports_CompanyId_NormalizedReportNumber",
                schema: "EmployeeRelations",
                table: "IncidentReports",
                columns: new[] { "CompanyId", "NormalizedReportNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncidentReports_CompanyId_Status_IncidentAtUtc",
                schema: "EmployeeRelations",
                table: "IncidentReports",
                columns: new[] { "CompanyId", "Status", "IncidentAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentWitnesses_CompanyId_IncidentReportId",
                schema: "EmployeeRelations",
                table: "IncidentWitnesses",
                columns: new[] { "CompanyId", "IncidentReportId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncidentAttachments",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "IncidentParticipants",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "IncidentWitnesses",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "IncidentReports",
                schema: "EmployeeRelations");
        }
    }
}
