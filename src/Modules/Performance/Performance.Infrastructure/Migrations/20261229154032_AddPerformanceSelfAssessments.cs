using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceSelfAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AssessmentRevision",
                schema: "performance",
                table: "Evaluations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "SelfAssessments",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmissionNumber = table.Column<int>(type: "int", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReturnReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SelfAssessments", x => x.Id);
                    table.UniqueConstraint("AK_SelfAssessments_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_SelfAssessments_Evaluations_CompanyId_PeriodId_EvaluationId",
                        columns: x => new { x.CompanyId, x.PeriodId, x.EvaluationId },
                        principalSchema: "performance",
                        principalTable: "Evaluations",
                        principalColumns: new[] { "CompanyId", "PeriodId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SelfAssessmentSubmissions",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    GoalProgressJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SelfAssessmentSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SelfAssessmentSubmissions_SelfAssessments_CompanyId_AssessmentId",
                        columns: x => new { x.CompanyId, x.AssessmentId },
                        principalSchema: "performance",
                        principalTable: "SelfAssessments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SelfAssessments_CompanyId_EvaluationId",
                schema: "performance",
                table: "SelfAssessments",
                columns: new[] { "CompanyId", "EvaluationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SelfAssessments_CompanyId_PeriodId_EvaluationId",
                schema: "performance",
                table: "SelfAssessments",
                columns: new[] { "CompanyId", "PeriodId", "EvaluationId" });

            migrationBuilder.CreateIndex(
                name: "IX_SelfAssessmentSubmissions_CompanyId_AssessmentId_Number",
                schema: "performance",
                table: "SelfAssessmentSubmissions",
                columns: new[] { "CompanyId", "AssessmentId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SelfAssessmentSubmissions",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "SelfAssessments",
                schema: "performance");

            migrationBuilder.DropColumn(
                name: "AssessmentRevision",
                schema: "performance",
                table: "Evaluations");
        }
    }
}
