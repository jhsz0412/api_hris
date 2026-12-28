using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCandidateRetentionAndCommunications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_Disposition",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_Identity",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.AddColumn<bool>(
                name: "DataDisposed",
                schema: "recruitment",
                table: "Candidates",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmailVerifiedAtUtc",
                schema: "recruitment",
                table: "Candidates",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ApplicantCommunications",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InterviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InterviewStartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Type = table.Column<int>(type: "int", nullable: false),
                    StageCode = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LeaseUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SuppressedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicantCommunications", x => x.Id);
                    table.UniqueConstraint("AK_ApplicantCommunications_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ApplicantCommunications_References", "(([Type] BETWEEN 1 AND 3 AND [InterviewId] IS NULL AND [InterviewStartsAtUtc] IS NULL) OR ([Type] BETWEEN 4 AND 6 AND [InterviewId] IS NOT NULL AND [InterviewStartsAtUtc] IS NOT NULL)) AND ([Type] <> 2 OR [StageCode] IS NOT NULL)");
                    table.CheckConstraint("CK_ApplicantCommunications_State", "[Attempts] >= 0 AND ([SentAtUtc] IS NULL OR ([SuppressedAtUtc] IS NULL AND [FailedAtUtc] IS NULL AND [LeaseUntilUtc] IS NULL)) AND ([SuppressedAtUtc] IS NULL OR ([FailedAtUtc] IS NULL AND [LeaseUntilUtc] IS NULL)) AND ([FailedAtUtc] IS NULL OR [LeaseUntilUtc] IS NULL)");
                    table.CheckConstraint("CK_ApplicantCommunications_Type", "[Type] BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_ApplicantCommunications_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApplicantCommunications_Interviews_CompanyId_InterviewId",
                        columns: x => new { x.CompanyId, x.InterviewId },
                        principalSchema: "recruitment",
                        principalTable: "Interviews",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApplicantCommunications_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateFileDeletions",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageKey = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateFileDeletions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_RetainUntil",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "RetainUntil" },
                filter: "[RetainUntil] IS NOT NULL AND [LegalHold] = 0 AND [DataDisposed] = 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_Disposed",
                schema: "recruitment",
                table: "Candidates",
                sql: "[DataDisposed] = 0 OR ([RecruitmentConsent] = 0 AND [TalentPoolConsent] = 0 AND [TalentCategoryId] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_Disposition",
                schema: "recruitment",
                table: "Candidates",
                sql: "[Disposition] BETWEEN 1 AND 4 AND ([Disposition] <> 4 OR [DataDisposed] = 1) AND (([Disposition] = 3 AND [MergedIntoId] IS NOT NULL AND [MergedIntoId] <> [Id]) OR ([Disposition] <> 3 AND [MergedIntoId] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_Identity",
                schema: "recruitment",
                table: "Candidates",
                sql: "([DataDisposed] = 1 AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [NormalizedPhone] IS NULL AND [Address] IS NULL AND [EmployeeId] IS NULL) OR ([DataDisposed] = 0 AND [EmployeeId] IS NULL AND [FirstName] IS NOT NULL AND [LastName] IS NOT NULL AND ([NormalizedEmail] IS NOT NULL OR [NormalizedPhone] IS NOT NULL)) OR ([DataDisposed] = 0 AND [EmployeeId] IS NOT NULL AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [Address] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_VerifiedEmail",
                schema: "recruitment",
                table: "Candidates",
                sql: "[EmailVerifiedAtUtc] IS NULL OR ([EmployeeId] IS NULL AND [NormalizedEmail] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ApplicantCommunications_CompanyId_ApplicationId",
                schema: "recruitment",
                table: "ApplicantCommunications",
                columns: new[] { "CompanyId", "ApplicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_ApplicantCommunications_CompanyId_CandidateId",
                schema: "recruitment",
                table: "ApplicantCommunications",
                columns: new[] { "CompanyId", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_ApplicantCommunications_CompanyId_InterviewId_CreatedAtUtc",
                schema: "recruitment",
                table: "ApplicantCommunications",
                columns: new[] { "CompanyId", "InterviewId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ApplicantCommunications_NextAttemptAtUtc",
                schema: "recruitment",
                table: "ApplicantCommunications",
                column: "NextAttemptAtUtc",
                filter: "[SentAtUtc] IS NULL AND [SuppressedAtUtc] IS NULL AND [FailedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateFileDeletions_CompanyId_StorageKey",
                schema: "recruitment",
                table: "CandidateFileDeletions",
                columns: new[] { "CompanyId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateFileDeletions_NextAttemptAtUtc",
                schema: "recruitment",
                table: "CandidateFileDeletions",
                column: "NextAttemptAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApplicantCommunications",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateFileDeletions",
                schema: "recruitment");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_CompanyId_RetainUntil",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_Disposed",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_Disposition",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_Identity",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Candidates_VerifiedEmail",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "DataDisposed",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.DropColumn(
                name: "EmailVerifiedAtUtc",
                schema: "recruitment",
                table: "Candidates");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_Disposition",
                schema: "recruitment",
                table: "Candidates",
                sql: "[Disposition] BETWEEN 1 AND 3 AND (([Disposition] = 3 AND [MergedIntoId] IS NOT NULL AND [MergedIntoId] <> [Id]) OR ([Disposition] <> 3 AND [MergedIntoId] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Candidates_Identity",
                schema: "recruitment",
                table: "Candidates",
                sql: "([EmployeeId] IS NULL AND [FirstName] IS NOT NULL AND [LastName] IS NOT NULL AND ([NormalizedEmail] IS NOT NULL OR [NormalizedPhone] IS NOT NULL)) OR ([EmployeeId] IS NOT NULL AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [NormalizedPhone] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [Address] IS NULL)");
        }
    }
}
