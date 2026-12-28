using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDisciplinaryCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DisciplinaryCases",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedCaseNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RespondentEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedInvestigatorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Allegations = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    OpenedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TargetDecisionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosureReasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosureRemarks = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryCases", x => x.Id);
                    table.UniqueConstraint("AK_DisciplinaryCases_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_DisciplinaryCases_Allegations", "LEN([Allegations]) > 0");
                    table.CheckConstraint("CK_DisciplinaryCases_Number", "LEN([CaseNumber]) > 0");
                    table.ForeignKey(
                        name: "FK_DisciplinaryCases_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CaseAssignments",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvestigatorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaseAssignments_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CaseAssignments_DisciplinaryCases_CompanyId_CaseId",
                        columns: x => new { x.CompanyId, x.CaseId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "DisciplinaryCases",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "CaseHistories",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Details = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaseHistories_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CaseHistories_DisciplinaryCases_CompanyId_CaseId",
                        columns: x => new { x.CompanyId, x.CaseId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "DisciplinaryCases",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "CaseIncidents",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IncidentReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LinkedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseIncidents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaseIncidents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CaseIncidents_DisciplinaryCases_CompanyId_CaseId",
                        columns: x => new { x.CompanyId, x.CaseId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "DisciplinaryCases",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_CaseAssignments_CompanyId_CaseId_IsActive",
                schema: "EmployeeRelations",
                table: "CaseAssignments",
                columns: new[] { "CompanyId", "CaseId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseHistories_CompanyId_CaseId_OccurredAtUtc",
                schema: "EmployeeRelations",
                table: "CaseHistories",
                columns: new[] { "CompanyId", "CaseId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseIncidents_CompanyId_CaseId_IncidentReportId",
                schema: "EmployeeRelations",
                table: "CaseIncidents",
                columns: new[] { "CompanyId", "CaseId", "IncidentReportId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryCases_CompanyId_NormalizedCaseNumber",
                schema: "EmployeeRelations",
                table: "DisciplinaryCases",
                columns: new[] { "CompanyId", "NormalizedCaseNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryCases_CompanyId_RespondentEmployeeId_Status",
                schema: "EmployeeRelations",
                table: "DisciplinaryCases",
                columns: new[] { "CompanyId", "RespondentEmployeeId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CaseAssignments",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "CaseHistories",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "CaseIncidents",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "DisciplinaryCases",
                schema: "EmployeeRelations");
        }
    }
}
