using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceFinalResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FinalVersion",
                schema: "performance",
                table: "Evaluations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReleasedVersion",
                schema: "performance",
                table: "Evaluations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SupervisorReviewSubmissions_CompanyId_Id",
                schema: "performance",
                table: "SupervisorReviewSubmissions",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "FinalResults",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupervisorSubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    SupervisorRating = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Rating = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Classification = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Comments = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    AdjustmentReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    AmendmentReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OutcomeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovalMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReturnRequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReleasedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgmentComment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Disagreed = table.Column<bool>(type: "bit", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinalResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinalResults_Evaluations_CompanyId_PeriodId_EvaluationId",
                        columns: x => new { x.CompanyId, x.PeriodId, x.EvaluationId },
                        principalSchema: "performance",
                        principalTable: "Evaluations",
                        principalColumns: new[] { "CompanyId", "PeriodId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinalResults_SupervisorReviewSubmissions_CompanyId_SupervisorSubmissionId",
                        columns: x => new { x.CompanyId, x.SupervisorSubmissionId },
                        principalSchema: "performance",
                        principalTable: "SupervisorReviewSubmissions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinalResults_CompanyId_EvaluationId_Version",
                schema: "performance",
                table: "FinalResults",
                columns: new[] { "CompanyId", "EvaluationId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinalResults_CompanyId_PeriodId_EvaluationId",
                schema: "performance",
                table: "FinalResults",
                columns: new[] { "CompanyId", "PeriodId", "EvaluationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinalResults_CompanyId_SubmissionKey",
                schema: "performance",
                table: "FinalResults",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true,
                filter: "[SubmissionKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinalResults_CompanyId_SupervisorSubmissionId",
                schema: "performance",
                table: "FinalResults",
                columns: new[] { "CompanyId", "SupervisorSubmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinalResults_NextAttemptUtc",
                schema: "performance",
                table: "FinalResults",
                column: "NextAttemptUtc",
                filter: "[NextAttemptUtc] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinalResults",
                schema: "performance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SupervisorReviewSubmissions_CompanyId_Id",
                schema: "performance",
                table: "SupervisorReviewSubmissions");

            migrationBuilder.DropColumn(
                name: "FinalVersion",
                schema: "performance",
                table: "Evaluations");

            migrationBuilder.DropColumn(
                name: "ReleasedVersion",
                schema: "performance",
                table: "Evaluations");
        }
    }
}
