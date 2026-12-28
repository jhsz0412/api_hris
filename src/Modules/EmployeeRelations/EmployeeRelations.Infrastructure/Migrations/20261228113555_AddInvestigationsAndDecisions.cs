using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInvestigationsAndDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InvestigationRecords",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvestigatorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    InterviewNotes = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: true),
                    Recommendation = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: true),
                    StartedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CompletedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvestigationRecords", x => x.Id);
                    table.UniqueConstraint("AK_InvestigationRecords_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_InvestigationRecords_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "NoticesOfDecision",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedDecisionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RespondentEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvestigationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecisionText = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    OutcomeRemarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IssuanceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticesOfDecision", x => x.Id);
                    table.CheckConstraint("CK_NOD_Number", "LEN([DecisionNumber]) > 0");
                    table.CheckConstraint("CK_NOD_Text", "LEN([DecisionText]) > 0");
                    table.ForeignKey(
                        name: "FK_NoticesOfDecision_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InvestigationEvidence",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvestigationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvestigationEvidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvestigationEvidence_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InvestigationEvidence_InvestigationRecords_CompanyId_InvestigationId",
                        columns: x => new { x.CompanyId, x.InvestigationId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "InvestigationRecords",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "InvestigationFindings",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvestigationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyOffenseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Allegation = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Rationale = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvestigationFindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvestigationFindings_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InvestigationFindings_InvestigationRecords_CompanyId_InvestigationId",
                        columns: x => new { x.CompanyId, x.InvestigationId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "InvestigationRecords",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationEvidence_CompanyId_InvestigationId",
                schema: "EmployeeRelations",
                table: "InvestigationEvidence",
                columns: new[] { "CompanyId", "InvestigationId" });

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationFindings_CompanyId_InvestigationId",
                schema: "EmployeeRelations",
                table: "InvestigationFindings",
                columns: new[] { "CompanyId", "InvestigationId" });

            migrationBuilder.CreateIndex(
                name: "IX_InvestigationRecords_CompanyId_CaseId_StartedDate",
                schema: "EmployeeRelations",
                table: "InvestigationRecords",
                columns: new[] { "CompanyId", "CaseId", "StartedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticesOfDecision_CompanyId_CaseId_Status",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                columns: new[] { "CompanyId", "CaseId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticesOfDecision_CompanyId_NormalizedDecisionNumber",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                columns: new[] { "CompanyId", "NormalizedDecisionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InvestigationEvidence",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "InvestigationFindings",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "NoticesOfDecision",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "InvestigationRecords",
                schema: "EmployeeRelations");
        }
    }
}
