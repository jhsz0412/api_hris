using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformancePeriodsAndAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Revisions_CompanyId_Id",
                schema: "performance",
                table: "Revisions",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "Periods",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EvaluationTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CoverageStart = table.Column<DateOnly>(type: "date", nullable: false),
                    CoverageEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AssignmentRevision = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Deadlines_FinalReview = table.Column<DateOnly>(type: "date", nullable: false),
                    Deadlines_GoalSetting = table.Column<DateOnly>(type: "date", nullable: false),
                    Deadlines_SelfAssessment = table.Column<DateOnly>(type: "date", nullable: false),
                    Deadlines_Supervisor = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Periods", x => x.Id);
                    table.UniqueConstraint("AK_Periods_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Performance_Period_Status", "[Status] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_Periods_Revisions_CompanyId_TemplateRevisionId",
                        columns: x => new { x.CompanyId, x.TemplateRevisionId },
                        principalSchema: "performance",
                        principalTable: "Revisions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Evaluations",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewerEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewerName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    DistinctKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Employment_DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employment_DepartmentName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Employment_EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employment_EmployeeName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Employment_EmployeeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Employment_EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employment_EmploymentTypeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Employment_PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employment_PositionName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Evaluations", x => x.Id);
                    table.UniqueConstraint("AK_Evaluations_CompanyId_PeriodId_Id", x => new { x.CompanyId, x.PeriodId, x.Id });
                    table.ForeignKey(
                        name: "FK_Evaluations_Periods_CompanyId_PeriodId",
                        columns: x => new { x.CompanyId, x.PeriodId },
                        principalSchema: "performance",
                        principalTable: "Periods",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Evaluations_Revisions_CompanyId_TemplateRevisionId",
                        columns: x => new { x.CompanyId, x.TemplateRevisionId },
                        principalSchema: "performance",
                        principalTable: "Revisions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LifecycleEvents",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    PreviousReviewerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NewReviewerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LifecycleEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LifecycleEvents_Evaluations_CompanyId_PeriodId_EvaluationId",
                        columns: x => new { x.CompanyId, x.PeriodId, x.EvaluationId },
                        principalSchema: "performance",
                        principalTable: "Evaluations",
                        principalColumns: new[] { "CompanyId", "PeriodId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LifecycleEvents_Periods_CompanyId_PeriodId",
                        columns: x => new { x.CompanyId, x.PeriodId },
                        principalSchema: "performance",
                        principalTable: "Periods",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_EmployeeId",
                schema: "performance",
                table: "Evaluations",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_PeriodId_EmployeeId_DistinctKey",
                schema: "performance",
                table: "Evaluations",
                columns: new[] { "CompanyId", "PeriodId", "EmployeeId", "DistinctKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_ReviewerEmployeeId_Status",
                schema: "performance",
                table: "Evaluations",
                columns: new[] { "CompanyId", "ReviewerEmployeeId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Evaluations_CompanyId_TemplateRevisionId",
                schema: "performance",
                table: "Evaluations",
                columns: new[] { "CompanyId", "TemplateRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_LifecycleEvents_CompanyId_PeriodId_EvaluationId_OccurredAtUtc",
                schema: "performance",
                table: "LifecycleEvents",
                columns: new[] { "CompanyId", "PeriodId", "EvaluationId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Periods_CompanyId_Status_CoverageStart",
                schema: "performance",
                table: "Periods",
                columns: new[] { "CompanyId", "Status", "CoverageStart" });

            migrationBuilder.CreateIndex(
                name: "IX_Periods_CompanyId_TemplateRevisionId",
                schema: "performance",
                table: "Periods",
                columns: new[] { "CompanyId", "TemplateRevisionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LifecycleEvents",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "Evaluations",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "Periods",
                schema: "performance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Revisions_CompanyId_Id",
                schema: "performance",
                table: "Revisions");
        }
    }
}
