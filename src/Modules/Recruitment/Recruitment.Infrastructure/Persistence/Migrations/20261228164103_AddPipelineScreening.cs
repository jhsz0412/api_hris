using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPipelineScreening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_JobApplications_Pipeline",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.AddColumn<int>(
                name: "Outcome",
                schema: "recruitment",
                table: "JobApplications",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OutcomeAtUtc",
                schema: "recruitment",
                table: "JobApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OutcomeReasonId",
                schema: "recruitment",
                table: "JobApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RecruiterEmployeeId",
                schema: "recruitment",
                table: "JobApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreeningJson",
                schema: "recruitment",
                table: "JobApplications",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreeningRecommendation",
                schema: "recruitment",
                table: "JobApplications",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ScreeningReviewedAtUtc",
                schema: "recruitment",
                table: "JobApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreeningTemplateJson",
                schema: "recruitment",
                table: "JobApplications",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StageEnteredAtUtc",
                schema: "recruitment",
                table: "JobApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ApplicationActivities",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    FromStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ToStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Outcome = table.Column<int>(type: "int", nullable: true),
                    ReasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecruiterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1800)", maxLength: 1800, nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationActivities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ApplicationActivities_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VacancyScreenings",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CriteriaJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StageTargetDays = table.Column<int>(type: "int", nullable: false),
                    AllowReapplication = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VacancyScreenings", x => new { x.CompanyId, x.VacancyId });
                    table.CheckConstraint("CK_VacancyScreenings_Json", "ISJSON([QuestionsJson]) = 1 AND ISJSON([CriteriaJson]) = 1");
                    table.CheckConstraint("CK_VacancyScreenings_TargetDays", "[StageTargetDays] BETWEEN 1 AND 365");
                    table.ForeignKey(
                        name: "FK_VacancyScreenings_Vacancies_CompanyId_VacancyId",
                        columns: x => new { x.CompanyId, x.VacancyId },
                        principalSchema: "recruitment",
                        principalTable: "Vacancies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobApplications_Pipeline",
                schema: "recruitment",
                table: "JobApplications",
                sql: "[PipelineRevision] > 0 AND ISJSON([PipelineSnapshotJson]) = 1 AND ([ScreeningJson] IS NULL OR ISJSON([ScreeningJson]) = 1) AND ([ScreeningTemplateJson] IS NULL OR ISJSON([ScreeningTemplateJson]) = 1)");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationActivities_CompanyId_ApplicationId_OccurredAtUtc",
                schema: "recruitment",
                table: "ApplicationActivities",
                columns: new[] { "CompanyId", "ApplicationId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_VacancyScreenings_CompanyId_VacancyId",
                schema: "recruitment",
                table: "VacancyScreenings",
                columns: new[] { "CompanyId", "VacancyId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApplicationActivities",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "VacancyScreenings",
                schema: "recruitment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JobApplications_Pipeline",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "Outcome",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "OutcomeAtUtc",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "OutcomeReasonId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "RecruiterEmployeeId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "ScreeningJson",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "ScreeningRecommendation",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "ScreeningReviewedAtUtc",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "ScreeningTemplateJson",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "StageEnteredAtUtc",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobApplications_Pipeline",
                schema: "recruitment",
                table: "JobApplications",
                sql: "[PipelineRevision] > 0 AND ISJSON([PipelineSnapshotJson]) = 1");
        }
    }
}
