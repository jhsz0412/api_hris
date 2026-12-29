using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceSupervisorReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReviewerRevision",
                schema: "performance",
                table: "Evaluations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "SupervisorReviews",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewerEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewerRevision = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmissionNumber = table.Column<int>(type: "int", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupervisorReviews", x => x.Id);
                    table.UniqueConstraint("AK_SupervisorReviews_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_SupervisorReviews_Evaluations_CompanyId_PeriodId_EvaluationId",
                        columns: x => new { x.CompanyId, x.PeriodId, x.EvaluationId },
                        principalSchema: "performance",
                        principalTable: "Evaluations",
                        principalColumns: new[] { "CompanyId", "PeriodId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupervisorReviewSubmissions",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    ContentJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ScoreJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    GoalProgressJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupervisorReviewSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupervisorReviewSubmissions_SupervisorReviews_CompanyId_ReviewId",
                        columns: x => new { x.CompanyId, x.ReviewId },
                        principalSchema: "performance",
                        principalTable: "SupervisorReviews",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupervisorReviews_CompanyId_EvaluationId_ReviewerRevision",
                schema: "performance",
                table: "SupervisorReviews",
                columns: new[] { "CompanyId", "EvaluationId", "ReviewerRevision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupervisorReviews_CompanyId_PeriodId_EvaluationId",
                schema: "performance",
                table: "SupervisorReviews",
                columns: new[] { "CompanyId", "PeriodId", "EvaluationId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupervisorReviewSubmissions_CompanyId_ReviewId_Number",
                schema: "performance",
                table: "SupervisorReviewSubmissions",
                columns: new[] { "CompanyId", "ReviewId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupervisorReviewSubmissions",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "SupervisorReviews",
                schema: "performance");

            migrationBuilder.DropColumn(
                name: "ReviewerRevision",
                schema: "performance",
                table: "Evaluations");
        }
    }
}
