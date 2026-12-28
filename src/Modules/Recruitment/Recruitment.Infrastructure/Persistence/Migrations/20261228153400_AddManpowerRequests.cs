using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruitment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddManpowerRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ManpowerRequests",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    RequesterEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PriorityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReplacementEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Justification = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    RequestedHeadcount = table.Column<int>(type: "int", nullable: false),
                    ApprovedHeadcount = table.Column<int>(type: "int", nullable: true),
                    TargetHiringDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CompensationMin = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CompensationMax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalWorkflowVersion = table.Column<int>(type: "int", nullable: true),
                    PendingClosure = table.Column<int>(type: "int", nullable: true),
                    ClosureReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ClosureActor = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManpowerRequests", x => x.Id);
                    table.UniqueConstraint("AK_ManpowerRequests_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_ManpowerRequests_Approval", "([Status] = 4 AND [ApprovedHeadcount] IS NOT NULL AND [ApprovalRequestId] IS NOT NULL) OR ([Status] <> 4 AND [ApprovedHeadcount] IS NULL)");
                    table.CheckConstraint("CK_ManpowerRequests_Compensation", "([CompensationMin] IS NULL AND [CompensationMax] IS NULL AND [Currency] IS NULL) OR ([CompensationMin] IS NOT NULL AND [CompensationMax] IS NOT NULL AND [Currency] IS NOT NULL AND [CompensationMin] >= 0 AND [CompensationMax] >= [CompensationMin])");
                    table.CheckConstraint("CK_ManpowerRequests_Headcount", "[RequestedHeadcount] BETWEEN 1 AND 1000 AND ([ApprovedHeadcount] IS NULL OR [ApprovedHeadcount] BETWEEN 1 AND [RequestedHeadcount])");
                });

            migrationBuilder.CreateTable(
                name: "ManpowerApprovalReceipts",
                schema: "recruitment",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManpowerApprovalReceipts", x => new { x.CompanyId, x.EventId });
                    table.ForeignKey(
                        name: "FK_ManpowerApprovalReceipts_ManpowerRequests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "recruitment",
                        principalTable: "ManpowerRequests",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManpowerAttachments",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManpowerAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManpowerAttachments_ManpowerRequests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "recruitment",
                        principalTable: "ManpowerRequests",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManpowerHistory",
                schema: "recruitment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManpowerHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManpowerHistory_ManpowerRequests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "recruitment",
                        principalTable: "ManpowerRequests",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerApprovalReceipts_CompanyId_RequestId",
                schema: "recruitment",
                table: "ManpowerApprovalReceipts",
                columns: new[] { "CompanyId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerAttachments_CompanyId_RequestId",
                schema: "recruitment",
                table: "ManpowerAttachments",
                columns: new[] { "CompanyId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerHistory_CompanyId_RequestId_OccurredAtUtc",
                schema: "recruitment",
                table: "ManpowerHistory",
                columns: new[] { "CompanyId", "RequestId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerRequests_CompanyId_CreatedAtUtc",
                schema: "recruitment",
                table: "ManpowerRequests",
                columns: new[] { "CompanyId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerRequests_CompanyId_Number",
                schema: "recruitment",
                table: "ManpowerRequests",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerRequests_CompanyId_RequesterEmployeeId_CreatedAtUtc",
                schema: "recruitment",
                table: "ManpowerRequests",
                columns: new[] { "CompanyId", "RequesterEmployeeId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerRequests_CompanyId_SubmissionKey",
                schema: "recruitment",
                table: "ManpowerRequests",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true,
                filter: "[SubmissionKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ManpowerRequests_NextAttemptUtc",
                schema: "recruitment",
                table: "ManpowerRequests",
                column: "NextAttemptUtc",
                filter: "[NextAttemptUtc] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ManpowerApprovalReceipts",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "ManpowerAttachments",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "ManpowerHistory",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "ManpowerRequests",
                schema: "recruitment");
        }
    }
}
