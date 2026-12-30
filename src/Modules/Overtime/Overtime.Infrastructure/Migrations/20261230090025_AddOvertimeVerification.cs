using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Overtime.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOvertimeVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VerificationRevisions",
                schema: "overtime",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedMinutes = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerificationRevisions", x => new { x.CompanyId, x.RecordId, x.Version });
                    table.CheckConstraint("CK_Overtime_VerifiedMinutes", "[VerifiedMinutes] >= 0");
                    table.ForeignKey(
                        name: "FK_VerificationRevisions_Requests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "overtime",
                        principalTable: "Requests",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRevisions_CompanyId_EmployeeId_WorkDate",
                schema: "overtime",
                table: "VerificationRevisions",
                columns: new[] { "CompanyId", "EmployeeId", "WorkDate" });

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRevisions_CompanyId_RecordId_OperationId",
                schema: "overtime",
                table: "VerificationRevisions",
                columns: new[] { "CompanyId", "RecordId", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VerificationRevisions_CompanyId_RequestId",
                schema: "overtime",
                table: "VerificationRevisions",
                columns: new[] { "CompanyId", "RequestId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VerificationRevisions",
                schema: "overtime");
        }
    }
}
