using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCandidateAssessmentsAndVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References");

            migrationBuilder.CreateTable(
                name: "CandidateAssessments",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedToEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Instructions = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ScheduledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    MaximumScore = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    PassingScore = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    Score = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    EvaluatorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultEnteredByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateAssessments", x => x.Id);
                    table.UniqueConstraint("AK_CandidateAssessments_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_CandidateAssessments_Completion", "([Status] IN (1, 5) AND [CompletedAtUtc] IS NULL) OR ([Status] IN (2, 3, 4) AND [CompletedAtUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_CandidateAssessments_Scores", "(([MaximumScore] IS NULL AND [PassingScore] IS NULL AND [Score] IS NULL) OR ([MaximumScore] >= 0 AND [PassingScore] BETWEEN 0 AND [MaximumScore] AND ([Score] IS NULL OR [Score] BETWEEN 0 AND [MaximumScore])))");
                    table.CheckConstraint("CK_CandidateAssessments_Status", "[Status] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_CandidateAssessments_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CandidateAssessments_References_CompanyId_TypeId",
                        columns: x => new { x.CompanyId, x.TypeId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateVerifications",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResponsibleVerifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ConsentObtainedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConsentRecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ConsentEvidence = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Findings = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateVerifications", x => x.Id);
                    table.UniqueConstraint("AK_CandidateVerifications_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_CandidateVerifications_Consent", "([Status] IN (1, 5) OR ([ConsentObtainedAtUtc] IS NOT NULL AND [ConsentRecordedByUserId] IS NOT NULL AND [ConsentEvidence] IS NOT NULL))");
                    table.CheckConstraint("CK_CandidateVerifications_Dates", "([Status] = 1 AND [StartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 2 AND [StartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR ([Status] IN (3, 4) AND [StartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR ([Status] = 5)");
                    table.CheckConstraint("CK_CandidateVerifications_Status", "[Status] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_CandidateVerifications_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CandidateVerifications_References_CompanyId_TypeId",
                        columns: x => new { x.CompanyId, x.TypeId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateAssessmentAttachments",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    Checksum = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateAssessmentAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateAssessmentAttachments_CandidateAssessments_CompanyId_AssessmentId",
                        columns: x => new { x.CompanyId, x.AssessmentId },
                        principalSchema: "recruitment",
                        principalTable: "CandidateAssessments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CandidateAssessmentAttachments_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateVerificationAttachments",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    Checksum = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateVerificationAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateVerificationAttachments_CandidateVerifications_CompanyId_VerificationId",
                        columns: x => new { x.CompanyId, x.VerificationId },
                        principalSchema: "recruitment",
                        principalTable: "CandidateVerifications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CandidateVerificationAttachments_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References",
                sql: "[Kind] BETWEEN 1 AND 11");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateAssessmentAttachments_CompanyId_AssessmentId",
                schema: "recruitment",
                table: "CandidateAssessmentAttachments",
                columns: new[] { "CompanyId", "AssessmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateAssessmentAttachments_CompanyId_CandidateId_Checksum",
                schema: "recruitment",
                table: "CandidateAssessmentAttachments",
                columns: new[] { "CompanyId", "CandidateId", "Checksum" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateAssessments_CompanyId_ApplicationId_Status_DueOn",
                schema: "recruitment",
                table: "CandidateAssessments",
                columns: new[] { "CompanyId", "ApplicationId", "Status", "DueOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateAssessments_CompanyId_TypeId",
                schema: "recruitment",
                table: "CandidateAssessments",
                columns: new[] { "CompanyId", "TypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateVerificationAttachments_CompanyId_CandidateId_Checksum",
                schema: "recruitment",
                table: "CandidateVerificationAttachments",
                columns: new[] { "CompanyId", "CandidateId", "Checksum" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateVerificationAttachments_CompanyId_VerificationId",
                schema: "recruitment",
                table: "CandidateVerificationAttachments",
                columns: new[] { "CompanyId", "VerificationId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateVerifications_CompanyId_ApplicationId_TypeId",
                schema: "recruitment",
                table: "CandidateVerifications",
                columns: new[] { "CompanyId", "ApplicationId", "TypeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateVerifications_CompanyId_TypeId",
                schema: "recruitment",
                table: "CandidateVerifications",
                columns: new[] { "CompanyId", "TypeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CandidateAssessmentAttachments",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateVerificationAttachments",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateAssessments",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateVerifications",
                schema: "recruitment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References");

            migrationBuilder.AddCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References",
                sql: "[Kind] BETWEEN 1 AND 10");
        }
    }
}
