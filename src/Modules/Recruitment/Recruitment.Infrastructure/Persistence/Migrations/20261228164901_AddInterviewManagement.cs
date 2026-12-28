using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInterviewManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Interviews",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartsAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    MeetingUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Instructions = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ScorecardJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CandidateConfirmation = table.Column<int>(type: "int", nullable: false),
                    Attendance = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Interviews", x => x.Id);
                    table.UniqueConstraint("AK_Interviews_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Interviews_Round", "[Round] BETWEEN 1 AND 10");
                    table.CheckConstraint("CK_Interviews_Status", "[Status] BETWEEN 1 AND 4 AND [CandidateConfirmation] BETWEEN 1 AND 3 AND [Attendance] BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_Interviews_Time", "[EndsAtUtc] > [StartsAtUtc]");
                    table.ForeignKey(
                        name: "FK_Interviews_JobApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "recruitment",
                        principalTable: "JobApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Interviews_References_CompanyId_TypeId",
                        columns: x => new { x.CompanyId, x.TypeId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterviewScorecardTemplates",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompetenciesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterviewScorecardTemplates", x => x.Id);
                    table.CheckConstraint("CK_InterviewScorecardTemplates_Competencies", "ISJSON([CompetenciesJson]) = 1");
                    table.ForeignKey(
                        name: "FK_InterviewScorecardTemplates_References_CompanyId_TypeId",
                        columns: x => new { x.CompanyId, x.TypeId },
                        principalSchema: "recruitment",
                        principalTable: "References",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterviewEvaluations",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InterviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluatorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ScorecardJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RatingsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Summary = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Recommendation = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterviewEvaluations", x => x.Id);
                    table.UniqueConstraint("AK_InterviewEvaluations_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_InterviewEvaluations_Json", "ISJSON([ScorecardJson]) = 1 AND ISJSON([RatingsJson]) = 1");
                    table.CheckConstraint("CK_InterviewEvaluations_Status", "[Status] BETWEEN 1 AND 2 AND ([Recommendation] IS NULL OR [Recommendation] BETWEEN 1 AND 5)");
                    table.ForeignKey(
                        name: "FK_InterviewEvaluations_Interviews_CompanyId_InterviewId",
                        columns: x => new { x.CompanyId, x.InterviewId },
                        principalSchema: "recruitment",
                        principalTable: "Interviews",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterviewHistory",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InterviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterviewHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InterviewHistory_Interviews_CompanyId_InterviewId",
                        columns: x => new { x.CompanyId, x.InterviewId },
                        principalSchema: "recruitment",
                        principalTable: "Interviews",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterviewParticipants",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InterviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterviewParticipants", x => new { x.CompanyId, x.InterviewId, x.EmployeeId });
                    table.ForeignKey(
                        name: "FK_InterviewParticipants_Interviews_CompanyId_InterviewId",
                        columns: x => new { x.CompanyId, x.InterviewId },
                        principalSchema: "recruitment",
                        principalTable: "Interviews",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InterviewEvaluations_CompanyId_InterviewId_EvaluatorEmployeeId",
                schema: "recruitment",
                table: "InterviewEvaluations",
                columns: new[] { "CompanyId", "InterviewId", "EvaluatorEmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InterviewHistory_CompanyId_InterviewId_OccurredAtUtc",
                schema: "recruitment",
                table: "InterviewHistory",
                columns: new[] { "CompanyId", "InterviewId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_InterviewParticipants_CompanyId_EmployeeId_InterviewId",
                schema: "recruitment",
                table: "InterviewParticipants",
                columns: new[] { "CompanyId", "EmployeeId", "InterviewId" });

            migrationBuilder.CreateIndex(
                name: "IX_Interviews_CompanyId_ApplicationId_Round",
                schema: "recruitment",
                table: "Interviews",
                columns: new[] { "CompanyId", "ApplicationId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Interviews_CompanyId_StartsAtUtc_EndsAtUtc",
                schema: "recruitment",
                table: "Interviews",
                columns: new[] { "CompanyId", "StartsAtUtc", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Interviews_CompanyId_TypeId",
                schema: "recruitment",
                table: "Interviews",
                columns: new[] { "CompanyId", "TypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_InterviewScorecardTemplates_CompanyId_Name",
                schema: "recruitment",
                table: "InterviewScorecardTemplates",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InterviewScorecardTemplates_CompanyId_TypeId",
                schema: "recruitment",
                table: "InterviewScorecardTemplates",
                columns: new[] { "CompanyId", "TypeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InterviewEvaluations",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "InterviewHistory",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "InterviewParticipants",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "InterviewScorecardTemplates",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "Interviews",
                schema: "recruitment");
        }
    }
}
