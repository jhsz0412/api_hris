using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LeaveApplicationEvents",
                schema: "Leave",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveApplicationEvents", x => new { x.CompanyId, x.ApplicationId, x.Sequence });
                    table.ForeignKey(
                        name: "FK_LeaveApplicationEvents_LeaveApplications_CompanyId_ApplicationId",
                        columns: x => new { x.CompanyId, x.ApplicationId },
                        principalSchema: "Leave",
                        principalTable: "LeaveApplications",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO [Leave].[LeaveApplicationEvents]
                    ([CompanyId], [ApplicationId], [Sequence], [Kind], [Status], [OccurredAtUtc])
                SELECT [CompanyId], [Id], [Revision], 'Recorded', [Status], COALESCE([UpdatedAtUtc], [CreatedAtUtc])
                FROM [Leave].[LeaveApplications];
                """);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveApplications_CompanyId_OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications",
                columns: new[] { "CompanyId", "OriginalApplicationId" });

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveApplications_LeaveApplications_CompanyId_OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications",
                columns: new[] { "CompanyId", "OriginalApplicationId" },
                principalSchema: "Leave",
                principalTable: "LeaveApplications",
                principalColumns: new[] { "CompanyId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LeaveApplications_LeaveApplications_CompanyId_OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications");

            migrationBuilder.DropTable(
                name: "LeaveApplicationEvents",
                schema: "Leave");

            migrationBuilder.DropIndex(
                name: "IX_LeaveApplications_CompanyId_OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications");

            migrationBuilder.DropColumn(
                name: "OriginalApplicationId",
                schema: "Leave",
                table: "LeaveApplications");
        }
    }
}
