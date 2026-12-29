using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Performance.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddImprovementPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_FinalResults_CompanyId_Id",
                schema: "performance",
                table: "FinalResults",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "ImprovementPlans",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreationKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    EmployeeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SupervisorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupervisorName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    FinalResultId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TargetDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DefinitionJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ActivatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Outcome = table.Column<int>(type: "int", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdateCount = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImprovementPlans", x => x.Id);
                    table.UniqueConstraint("AK_ImprovementPlans_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_ImprovementPlans_FinalResults_CompanyId_FinalResultId",
                        columns: x => new { x.CompanyId, x.FinalResultId },
                        principalSchema: "performance",
                        principalTable: "FinalResults",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImprovementPlanEvents",
                schema: "performance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ObjectiveProgressJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PreviousTarget = table.Column<DateOnly>(type: "date", nullable: true),
                    Target = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImprovementPlanEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImprovementPlanEvents_ImprovementPlans_CompanyId_PlanId",
                        columns: x => new { x.CompanyId, x.PlanId },
                        principalSchema: "performance",
                        principalTable: "ImprovementPlans",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ImprovementPlanEvents_CompanyId_PlanId_OccurredAtUtc",
                schema: "performance",
                table: "ImprovementPlanEvents",
                columns: new[] { "CompanyId", "PlanId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ImprovementPlans_CompanyId_CreationKey",
                schema: "performance",
                table: "ImprovementPlans",
                columns: new[] { "CompanyId", "CreationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImprovementPlans_CompanyId_EmployeeId_TargetDate",
                schema: "performance",
                table: "ImprovementPlans",
                columns: new[] { "CompanyId", "EmployeeId", "TargetDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ImprovementPlans_CompanyId_FinalResultId",
                schema: "performance",
                table: "ImprovementPlans",
                columns: new[] { "CompanyId", "FinalResultId" });

            migrationBuilder.CreateIndex(
                name: "IX_ImprovementPlans_CompanyId_SupervisorEmployeeId_Status",
                schema: "performance",
                table: "ImprovementPlans",
                columns: new[] { "CompanyId", "SupervisorEmployeeId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImprovementPlanEvents",
                schema: "performance");

            migrationBuilder.DropTable(
                name: "ImprovementPlans",
                schema: "performance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_FinalResults_CompanyId_Id",
                schema: "performance",
                table: "FinalResults");
        }
    }
}
