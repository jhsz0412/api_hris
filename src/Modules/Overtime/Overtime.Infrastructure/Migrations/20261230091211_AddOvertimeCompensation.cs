using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Overtime.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOvertimeCompensation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompensationRevisions",
                schema: "overtime",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    VerificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerificationVersion = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    LeaveLedgerEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompensationRevisions", x => new { x.CompanyId, x.Id, x.Version });
                    table.ForeignKey(
                        name: "FK_CompensationRevisions_VerificationRevisions_CompanyId_VerificationId_VerificationVersion",
                        columns: x => new { x.CompanyId, x.VerificationId, x.VerificationVersion },
                        principalSchema: "overtime",
                        principalTable: "VerificationRevisions",
                        principalColumns: new[] { "CompanyId", "RecordId", "Version" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompensationRevisions_CompanyId_EmployeeId_Kind_Status",
                schema: "overtime",
                table: "CompensationRevisions",
                columns: new[] { "CompanyId", "EmployeeId", "Kind", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CompensationRevisions_CompanyId_VerificationId_OperationId",
                schema: "overtime",
                table: "CompensationRevisions",
                columns: new[] { "CompanyId", "VerificationId", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompensationRevisions_CompanyId_VerificationId_VerificationVersion",
                schema: "overtime",
                table: "CompensationRevisions",
                columns: new[] { "CompanyId", "VerificationId", "VerificationVersion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompensationRevisions",
                schema: "overtime");
        }
    }
}
