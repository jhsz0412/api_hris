using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCandidatesAndApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References");

            migrationBuilder.CreateTable(
                name: "Candidates",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreationKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    NormalizedPhone = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    BackgroundJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TalentCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TagsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Availability = table.Column<int>(type: "int", nullable: false),
                    Disposition = table.Column<int>(type: "int", nullable: false),
                    MergedIntoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    LegalHold = table.Column<bool>(type: "bit", nullable: false),
                    RecruitmentConsent = table.Column<bool>(type: "bit", nullable: false),
                    TalentPoolConsent = table.Column<bool>(type: "bit", nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Candidates", x => x.Id);
                    table.UniqueConstraint("AK_Candidates_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Candidates_Disposition", "[Disposition] BETWEEN 1 AND 3 AND (([Disposition] = 3 AND [MergedIntoId] IS NOT NULL AND [MergedIntoId] <> [Id]) OR ([Disposition] <> 3 AND [MergedIntoId] IS NULL))");
                    table.CheckConstraint("CK_Candidates_Identity", "([EmployeeId] IS NULL AND [FirstName] IS NOT NULL AND [LastName] IS NOT NULL AND ([NormalizedEmail] IS NOT NULL OR [NormalizedPhone] IS NOT NULL)) OR ([EmployeeId] IS NOT NULL AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [NormalizedPhone] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [Address] IS NULL)");
                    table.CheckConstraint("CK_Candidates_Json", "ISJSON([BackgroundJson]) = 1 AND ISJSON([TagsJson]) = 1");
                    table.CheckConstraint("CK_Candidates_TalentConsent", "[TalentCategoryId] IS NULL OR [TalentPoolConsent] = 1");
                    table.ForeignKey(
                        name: "FK_Candidates_Candidates_CompanyId_MergedIntoId",
                        columns: x => new { x.CompanyId, x.MergedIntoId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Candidates_References_CompanyId_SourceId",
                        columns: x => new { x.CompanyId, x.SourceId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Candidates_References_CompanyId_TalentCategoryId",
                        columns: x => new { x.CompanyId, x.TalentCategoryId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateEvents",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NoticeVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    RecruitmentConsent = table.Column<bool>(type: "bit", nullable: true),
                    TalentPoolConsent = table.Column<bool>(type: "bit", nullable: true),
                    RelatedCandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateEvents_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CandidateEvents_Candidates_CompanyId_RelatedCandidateId",
                        columns: x => new { x.CompanyId, x.RelatedCandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateFiles",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    Checksum = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateFiles_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CandidateNotes",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(2500)", maxLength: 2500, nullable: false),
                    Confidential = table.Column<bool>(type: "bit", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CandidateNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CandidateNotes_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobApplications",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalCandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PipelineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PipelineRevision = table.Column<int>(type: "int", nullable: false),
                    CurrentStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PipelineSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobApplications", x => x.Id);
                    table.UniqueConstraint("AK_JobApplications_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_JobApplications_Pipeline", "[PipelineRevision] > 0 AND ISJSON([PipelineSnapshotJson]) = 1");
                    table.ForeignKey(
                        name: "FK_JobApplications_Candidates_CompanyId_CandidateId",
                        columns: x => new { x.CompanyId, x.CandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobApplications_Candidates_CompanyId_OriginalCandidateId",
                        columns: x => new { x.CompanyId, x.OriginalCandidateId },
                        principalSchema: "recruitment",
                        principalTable: "Candidates",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobApplications_Pipelines_CompanyId_PipelineId",
                        columns: x => new { x.CompanyId, x.PipelineId },
                        principalSchema: "recruitment",
                        principalTable: "Pipelines",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobApplications_Vacancies_CompanyId_VacancyId",
                        columns: x => new { x.CompanyId, x.VacancyId },
                        principalSchema: "recruitment",
                        principalTable: "Vacancies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References",
                sql: "[Kind] BETWEEN 1 AND 10");

            migrationBuilder.CreateIndex(
                name: "IX_CandidateEvents_CompanyId_CandidateId",
                schema: "recruitment",
                table: "CandidateEvents",
                columns: new[] { "CompanyId", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateEvents_CompanyId_RelatedCandidateId",
                schema: "recruitment",
                table: "CandidateEvents",
                columns: new[] { "CompanyId", "RelatedCandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_CandidateFiles_CompanyId_CandidateId_Checksum",
                schema: "recruitment",
                table: "CandidateFiles",
                columns: new[] { "CompanyId", "CandidateId", "Checksum" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CandidateNotes_CompanyId_CandidateId",
                schema: "recruitment",
                table: "CandidateNotes",
                columns: new[] { "CompanyId", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_CreationKey",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "CreationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_Disposition_CreatedAtUtc",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "Disposition", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_EmployeeId",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "EmployeeId" },
                unique: true,
                filter: "[EmployeeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_MergedIntoId",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "MergedIntoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_NormalizedEmail",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "NormalizedEmail" },
                filter: "[NormalizedEmail] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_NormalizedPhone",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "NormalizedPhone" },
                filter: "[NormalizedPhone] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_Number",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_SourceId",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CompanyId_TalentCategoryId",
                schema: "recruitment",
                table: "Candidates",
                columns: new[] { "CompanyId", "TalentCategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_CandidateId_VacancyId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "CandidateId", "VacancyId" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_Number",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_OriginalCandidateId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "OriginalCandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_PipelineId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "PipelineId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_SubmissionKey",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_VacancyId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "VacancyId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CandidateEvents",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateFiles",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CandidateNotes",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "JobApplications",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "Candidates",
                schema: "recruitment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References");

            migrationBuilder.AddCheckConstraint(
                name: "CK_References_Kind",
                schema: "recruitment",
                table: "References",
                sql: "[Kind] BETWEEN 1 AND 9");
        }
    }
}
