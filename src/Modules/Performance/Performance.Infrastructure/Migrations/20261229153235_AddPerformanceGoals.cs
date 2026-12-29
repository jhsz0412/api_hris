using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Details",
                schema: "performance",
                table: "LifecycleEvents",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GoalId",
                schema: "performance",
                table: "LifecycleEvents",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GoalRevision",
                schema: "performance",
                table: "Evaluations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Goals",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    Criterion = table.Column<int>(type: "int", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(10,6)", precision: 10, scale: 6, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProposedBy = table.Column<int>(type: "int", nullable: false),
                    Actual = table.Column<decimal>(type: "decimal(16,4)", precision: 16, scale: 4, nullable: true),
                    QualitativeAchievement = table.Column<bool>(type: "bit", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    VerificationRemarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DocumentVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Target_Baseline = table.Column<decimal>(type: "decimal(16,4)", precision: 16, scale: 4, nullable: true),
                    Target_Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Target_Direction = table.Column<int>(type: "int", nullable: true),
                    Target_ExpectedOutcome = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Target_MeasurementType = table.Column<int>(type: "int", nullable: false),
                    Target_Target = table.Column<decimal>(type: "decimal(16,4)", precision: 16, scale: 4, nullable: true),
                    Target_TargetDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Target_Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Target_Unit = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Goals", x => x.Id);
                    table.CheckConstraint("CK_Performance_Goal_Status", "[Status] BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_Goals_Evaluations_CompanyId_PeriodId_EvaluationId",
                        columns: x => new { x.CompanyId, x.PeriodId, x.EvaluationId },
                        principalSchema: "performance",
                        principalTable: "Evaluations",
                        principalColumns: new[] { "CompanyId", "PeriodId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Goals_CompanyId_EvaluationId_Category_Criterion",
                schema: "performance",
                table: "Goals",
                columns: new[] { "CompanyId", "EvaluationId", "Category", "Criterion" },
                unique: true,
                filter: "[Status] <> 6");

            migrationBuilder.CreateIndex(
                name: "IX_Goals_CompanyId_PeriodId_EvaluationId",
                schema: "performance",
                table: "Goals",
                columns: new[] { "CompanyId", "PeriodId", "EvaluationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Goals",
                schema: "performance");

            migrationBuilder.DropColumn(
                name: "Details",
                schema: "performance",
                table: "LifecycleEvents");

            migrationBuilder.DropColumn(
                name: "GoalId",
                schema: "performance",
                table: "LifecycleEvents");

            migrationBuilder.DropColumn(
                name: "GoalRevision",
                schema: "performance",
                table: "Evaluations");
        }
    }
}
