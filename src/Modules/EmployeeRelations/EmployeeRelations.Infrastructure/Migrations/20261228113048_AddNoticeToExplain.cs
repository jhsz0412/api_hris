using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNoticeToExplain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NoticeToExplains",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NoticeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedNoticeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RespondentEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Allegations = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    Instructions = table.Column<string>(type: "nvarchar(max)", maxLength: 10000, nullable: false),
                    IssuanceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ResponseDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeToExplains", x => x.Id);
                    table.UniqueConstraint("AK_NoticeToExplains_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_NTE_Number", "LEN([NoticeNumber]) > 0");
                    table.CheckConstraint("CK_NTE_Text", "LEN([Allegations]) > 0 AND LEN([Instructions]) > 0");
                    table.ForeignKey(
                        name: "FK_NoticeToExplains_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EmployeeExplanations",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NoticeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RespondentEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExplanationText = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeExplanations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeExplanations_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeExplanations_NoticeToExplains_CompanyId_NoticeId",
                        columns: x => new { x.CompanyId, x.NoticeId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "NoticeToExplains",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "NoticeServiceRecords",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NoticeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ServiceMethod = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ServedToName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeServiceRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NoticeServiceRecords_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_NoticeServiceRecords_NoticeToExplains_CompanyId_NoticeId",
                        columns: x => new { x.CompanyId, x.NoticeId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "NoticeToExplains",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeExplanations_CompanyId_NoticeId",
                schema: "EmployeeRelations",
                table: "EmployeeExplanations",
                columns: new[] { "CompanyId", "NoticeId" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeServiceRecords_CompanyId_NoticeId",
                schema: "EmployeeRelations",
                table: "NoticeServiceRecords",
                columns: new[] { "CompanyId", "NoticeId" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeToExplains_CompanyId_NormalizedNoticeNumber",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                columns: new[] { "CompanyId", "NormalizedNoticeNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NoticeToExplains_CompanyId_RespondentEmployeeId_Status_ResponseDeadline",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                columns: new[] { "CompanyId", "RespondentEmployeeId", "Status", "ResponseDeadline" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeExplanations",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "NoticeServiceRecords",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "NoticeToExplains",
                schema: "EmployeeRelations");
        }
    }
}
