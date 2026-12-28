using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCareersApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobApplications_CompanyId_VacancyId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.AddColumn<Guid>(
                name: "PostingId",
                schema: "recruitment",
                table: "JobApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_JobPostings_CompanyId_Id",
                schema: "recruitment",
                table: "JobPostings",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "CareerAccessGrants",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PostingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reference = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareerAccessGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CareerAccessGrants_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CareerAccessGrants_JobPostings_CompanyId_PostingId",
                        columns: x => new { x.CompanyId, x.PostingId },
                        principalSchema: "recruitment",
                        principalTable: "JobPostings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CareerVerifications",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PostingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareerVerifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CareerVerifications_JobPostings_CompanyId_PostingId",
                        columns: x => new { x.CompanyId, x.PostingId },
                        principalSchema: "recruitment",
                        principalTable: "JobPostings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeApplicationDocuments",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LinkedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeApplicationDocuments", x => new { x.CompanyId, x.ApplicationId, x.DocumentId });
                    table.ForeignKey(
                        name: "FK_EmployeeApplicationDocuments_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_VacancyId_PostingId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "VacancyId", "PostingId" });

            migrationBuilder.CreateIndex(
                name: "IX_CareerAccessGrants_CompanyId_ApplicationId",
                schema: "recruitment",
                table: "CareerAccessGrants",
                columns: new[] { "CompanyId", "ApplicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_CareerAccessGrants_CompanyId_PostingId",
                schema: "recruitment",
                table: "CareerAccessGrants",
                columns: new[] { "CompanyId", "PostingId" });

            migrationBuilder.CreateIndex(
                name: "IX_CareerAccessGrants_CompanyId_Reference",
                schema: "recruitment",
                table: "CareerAccessGrants",
                columns: new[] { "CompanyId", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CareerAccessGrants_CompanyId_SubmissionKey",
                schema: "recruitment",
                table: "CareerAccessGrants",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CareerAccessGrants_CompanyId_TokenHash",
                schema: "recruitment",
                table: "CareerAccessGrants",
                columns: new[] { "CompanyId", "TokenHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CareerVerifications_CompanyId_NormalizedEmail_IssuedAtUtc",
                schema: "recruitment",
                table: "CareerVerifications",
                columns: new[] { "CompanyId", "NormalizedEmail", "IssuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CareerVerifications_CompanyId_PostingId",
                schema: "recruitment",
                table: "CareerVerifications",
                columns: new[] { "CompanyId", "PostingId" });

            migrationBuilder.CreateIndex(
                name: "IX_CareerVerifications_CompanyId_TokenHash",
                schema: "recruitment",
                table: "CareerVerifications",
                columns: new[] { "CompanyId", "TokenHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CareerVerifications_ExpiresAtUtc",
                schema: "recruitment",
                table: "CareerVerifications",
                column: "ExpiresAtUtc");

            migrationBuilder.AddForeignKey(
                name: "FK_JobApplications_JobPostings_CompanyId_VacancyId_PostingId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "VacancyId", "PostingId" },
                principalSchema: "recruitment",
                principalTable: "JobPostings",
                principalColumns: new[] { "CompanyId", "VacancyId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobApplications_JobPostings_CompanyId_VacancyId_PostingId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropTable(
                name: "CareerAccessGrants",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CareerVerifications",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "EmployeeApplicationDocuments",
                schema: "recruitment");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_JobPostings_CompanyId_Id",
                schema: "recruitment",
                table: "JobPostings");

            migrationBuilder.DropIndex(
                name: "IX_JobApplications_CompanyId_VacancyId_PostingId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "PostingId",
                schema: "recruitment",
                table: "JobApplications");

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_CompanyId_VacancyId",
                schema: "recruitment",
                table: "JobApplications",
                columns: new[] { "CompanyId", "VacancyId" });
        }
    }
}
