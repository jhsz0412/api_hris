using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVacanciesAndPostings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Vacancies",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ManpowerRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreationKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", maxLength: 6000, nullable: false),
                    Responsibilities = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Qualifications = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Skills = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Experience = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Education = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Arrangement = table.Column<int>(type: "int", nullable: false),
                    WorkLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecruiterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HiringManagerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OpensOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ClosesOn = table.Column<DateOnly>(type: "date", nullable: false),
                    PipelineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Headcount = table.Column<int>(type: "int", nullable: false),
                    ReservedHeadcount = table.Column<int>(type: "int", nullable: false),
                    HiredHeadcount = table.Column<int>(type: "int", nullable: false),
                    ShowCompensation = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vacancies", x => x.Id);
                    table.UniqueConstraint("AK_Vacancies_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Vacancies_Headcount", "[Headcount] BETWEEN 1 AND 1000 AND [ReservedHeadcount] >= 0 AND [HiredHeadcount] >= 0 AND [ReservedHeadcount] + [HiredHeadcount] <= [Headcount]");
                    table.CheckConstraint("CK_Vacancies_Status", "[Status] BETWEEN 1 AND 6 AND ([Status] <> 4 OR [HiredHeadcount] = [Headcount])");
                    table.CheckConstraint("CK_Vacancies_Window", "[OpensOn] <= [ClosesOn]");
                    table.ForeignKey(
                        name: "FK_Vacancies_ManpowerRequests_CompanyId_ManpowerRequestId",
                        columns: x => new { x.CompanyId, x.ManpowerRequestId },
                        principalSchema: "recruitment",
                        principalTable: "ManpowerRequests",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vacancies_Pipelines_CompanyId_PipelineId",
                        columns: x => new { x.CompanyId, x.PipelineId },
                        principalSchema: "recruitment",
                        principalTable: "Pipelines",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobPostings",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreationKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Channel = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Audience = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobPostings", x => x.Id);
                    table.UniqueConstraint("AK_JobPostings_CompanyId_VacancyId_Id", x => new { x.CompanyId, x.VacancyId, x.Id });
                    table.CheckConstraint("CK_JobPostings_Audience", "[Audience] BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_JobPostings_Status", "[Status] BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_JobPostings_Vacancies_CompanyId_VacancyId",
                        columns: x => new { x.CompanyId, x.VacancyId },
                        principalSchema: "recruitment",
                        principalTable: "Vacancies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VacancyHistory",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PostingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VacancyHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VacancyHistory_JobPostings_CompanyId_VacancyId_PostingId",
                        columns: x => new { x.CompanyId, x.VacancyId, x.PostingId },
                        principalSchema: "recruitment",
                        principalTable: "JobPostings",
                        principalColumns: new[] { "CompanyId", "VacancyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VacancyHistory_Vacancies_CompanyId_VacancyId",
                        columns: x => new { x.CompanyId, x.VacancyId },
                        principalSchema: "recruitment",
                        principalTable: "Vacancies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_CompanyId_CreationKey",
                schema: "recruitment",
                table: "JobPostings",
                columns: new[] { "CompanyId", "CreationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_CompanyId_Number",
                schema: "recruitment",
                table: "JobPostings",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_CompanyId_VacancyId_Audience_Channel",
                schema: "recruitment",
                table: "JobPostings",
                columns: new[] { "CompanyId", "VacancyId", "Audience", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_CompanyId_CreationKey",
                schema: "recruitment",
                table: "Vacancies",
                columns: new[] { "CompanyId", "CreationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_CompanyId_ManpowerRequestId_Status",
                schema: "recruitment",
                table: "Vacancies",
                columns: new[] { "CompanyId", "ManpowerRequestId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_CompanyId_Number",
                schema: "recruitment",
                table: "Vacancies",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_CompanyId_PipelineId",
                schema: "recruitment",
                table: "Vacancies",
                columns: new[] { "CompanyId", "PipelineId" });

            migrationBuilder.CreateIndex(
                name: "IX_VacancyHistory_CompanyId_VacancyId_OccurredAtUtc",
                schema: "recruitment",
                table: "VacancyHistory",
                columns: new[] { "CompanyId", "VacancyId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_VacancyHistory_CompanyId_VacancyId_PostingId",
                schema: "recruitment",
                table: "VacancyHistory",
                columns: new[] { "CompanyId", "VacancyId", "PostingId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VacancyHistory",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "JobPostings",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "Vacancies",
                schema: "recruitment");
        }
    }
}
