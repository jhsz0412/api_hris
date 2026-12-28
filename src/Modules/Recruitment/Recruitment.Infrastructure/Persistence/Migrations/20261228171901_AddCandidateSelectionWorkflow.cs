using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCandidateSelectionWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequiresFinalSelectionApproval",
                schema: "recruitment",
                table: "Pipelines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SelectionApprovalRequired",
                schema: "recruitment",
                table: "JobApplications",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CandidateSelections",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<int>(type: "int", nullable: false),
                    RecruiterRecommendation = table.Column<int>(type: "int", nullable: false),
                    HiringManagerRecommendation = table.Column<int>(type: "int", nullable: false),
                    Justification = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    ProposedStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedCompensation = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApplicantEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalWorkflowVersion = table.Column<int>(type: "int", nullable: true),
                    LastApprovalError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateSelections", x => x.Id);
                    table.UniqueConstraint("AK_CandidateSelections_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_CandidateSelections_Approval", "([Status] <> 3 OR ([Role] = 1 AND [SubmissionKey] IS NOT NULL AND [ApplicantEmployeeId] IS NOT NULL)) AND ([Status] <> 4 OR ([Role] = 1 AND [CompletedAtUtc] IS NOT NULL)) AND ([Status] <> 2 OR [Role] = 2)");
                    table.CheckConstraint("CK_CandidateSelections_Compensation", "([ProposedCompensation] IS NULL AND [Currency] IS NULL) OR ([ProposedCompensation] BETWEEN 0 AND 9999999999999999.99 AND [Currency] IS NOT NULL)");
                    table.CheckConstraint("CK_CandidateSelections_Recommendations", "[RecruiterRecommendation] BETWEEN 1 AND 3 AND [HiringManagerRecommendation] BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_CandidateSelections_Role", "[Role] BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_CandidateSelections_Status", "[Status] BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_CandidateSelections_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateSelectionApprovalReceipts",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SelectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateSelectionApprovalReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_CandidateSelectionApprovalReceipts_CandidateSelections_CompanyId_SelectionId",
                        columns: x => new { x.CompanyId, x.SelectionId },
                        principalSchema: "recruitment",
                        principalTable: "CandidateSelections",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateSelectionHistory",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SelectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Role = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RecruiterRecommendation = table.Column<int>(type: "int", nullable: false),
                    HiringManagerRecommendation = table.Column<int>(type: "int", nullable: false),
                    Justification = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    ProposedStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedCompensation = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateSelectionHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateSelectionHistory_CandidateSelections_CompanyId_SelectionId",
                        columns: x => new { x.CompanyId, x.SelectionId },
                        principalSchema: "recruitment",
                        principalTable: "CandidateSelections",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateSelectionApprovalReceipts_CompanyId_SelectionId",
                schema: "recruitment",
                table: "CandidateSelectionApprovalReceipts",
                columns: new[] { "CompanyId", "SelectionId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateSelectionHistory_CompanyId_SelectionId_OccurredAtUtc",
                schema: "recruitment",
                table: "CandidateSelectionHistory",
                columns: new[] { "CompanyId", "SelectionId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateSelections_CompanyId_ApplicationId",
                schema: "recruitment",
                table: "CandidateSelections",
                columns: new[] { "CompanyId", "ApplicationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateSelections_CompanyId_SubmissionKey",
                schema: "recruitment",
                table: "CandidateSelections",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true,
                filter: "[SubmissionKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateSelections_Status_NextAttemptUtc",
                schema: "recruitment",
                table: "CandidateSelections",
                columns: new[] { "Status", "NextAttemptUtc" },
                filter: "[NextAttemptUtc] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CandidateSelectionApprovalReceipts",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateSelectionHistory",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateSelections",
                schema: "recruitment");

            migrationBuilder.DropColumn(
                name: "RequiresFinalSelectionApproval",
                schema: "recruitment",
                table: "Pipelines");

            migrationBuilder.DropColumn(
                name: "SelectionApprovalRequired",
                schema: "recruitment",
                table: "JobApplications");
        }
    }
}
