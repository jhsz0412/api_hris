using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecruitmentJobOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequiresOfferApproval",
                schema: "recruitment",
                table: "Pipelines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "OfferApprovalRequired",
                schema: "recruitment",
                table: "JobApplications",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "JobOffers",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    ProposedStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Compensation = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                    BenefitsSummary = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    Terms = table.Column<string>(type: "nvarchar(max)", maxLength: 5000, nullable: false),
                    ValidThrough = table.Column<DateOnly>(type: "date", nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RespondedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DeclineReasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DocumentStorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DocumentChecksum = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalWorkflowVersion = table.Column<int>(type: "int", nullable: true),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalApplicantEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastApprovalError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    HeadcountReserved = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobOffers", x => x.Id);
                    table.UniqueConstraint("AK_JobOffers_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_JobOffers_Status", "[Status] BETWEEN 1 AND 9");
                    table.CheckConstraint("CK_JobOffers_Terms", "[Version] >= 1 AND [Compensation] >= 0 AND [ValidThrough] >= [ProposedStartDate]");
                    table.ForeignKey(
                        name: "FK_JobOffers_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobOffers_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobOffers_Vacancies_CompanyId_VacancyId",
                        columns: x => new { x.CompanyId, x.VacancyId },
                        principalSchema: "recruitment",
                        principalTable: "Vacancies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobOfferApprovalReceipts",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobOfferApprovalReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_JobOfferApprovalReceipts_JobOffers_CompanyId_OfferId",
                        columns: x => new { x.CompanyId, x.OfferId },
                        principalSchema: "recruitment",
                        principalTable: "JobOffers",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobOfferHistory",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProposedStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Compensation = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                    ValidThrough = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobOfferHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobOfferHistory_JobOffers_CompanyId_OfferId",
                        columns: x => new { x.CompanyId, x.OfferId },
                        principalSchema: "recruitment",
                        principalTable: "JobOffers",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobOfferApprovalReceipts_CompanyId_OfferId",
                schema: "recruitment",
                table: "JobOfferApprovalReceipts",
                columns: new[] { "CompanyId", "OfferId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobOfferHistory_CompanyId_OfferId_OccurredAtUtc",
                schema: "recruitment",
                table: "JobOfferHistory",
                columns: new[] { "CompanyId", "OfferId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_CompanyId_ApplicationId_Status",
                schema: "recruitment",
                table: "JobOffers",
                columns: new[] { "CompanyId", "ApplicationId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_CompanyId_ApplicationId_Version",
                schema: "recruitment",
                table: "JobOffers",
                columns: new[] { "CompanyId", "ApplicationId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_CompanyId_CandidateId",
                schema: "recruitment",
                table: "JobOffers",
                columns: new[] { "CompanyId", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_CompanyId_Number",
                schema: "recruitment",
                table: "JobOffers",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_CompanyId_VacancyId",
                schema: "recruitment",
                table: "JobOffers",
                columns: new[] { "CompanyId", "VacancyId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobOffers_NextAttemptUtc",
                schema: "recruitment",
                table: "JobOffers",
                column: "NextAttemptUtc",
                filter: "[NextAttemptUtc] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JobOfferApprovalReceipts",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "JobOfferHistory",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "JobOffers",
                schema: "recruitment");

            migrationBuilder.DropColumn(
                name: "RequiresOfferApproval",
                schema: "recruitment",
                table: "Pipelines");

            migrationBuilder.DropColumn(
                name: "OfferApprovalRequired",
                schema: "recruitment",
                table: "JobApplications");
        }
    }
}
