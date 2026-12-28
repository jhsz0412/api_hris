using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonnelManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMovementLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DestinationSetupNotes",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DestinationSetupRequired",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MovementApprovalReceipts",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppliedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovementApprovalReceipts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MovementApprovalReceipts_CompanyId_EventId",
                schema: "PersonnelManagement",
                table: "MovementApprovalReceipts",
                columns: new[] { "CompanyId", "EventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovementApprovalReceipts_CompanyId_MovementId",
                schema: "PersonnelManagement",
                table: "MovementApprovalReceipts",
                columns: new[] { "CompanyId", "MovementId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MovementApprovalReceipts",
                schema: "PersonnelManagement");

            migrationBuilder.DropColumn(
                name: "DestinationSetupNotes",
                schema: "PersonnelManagement",
                table: "EmployeeMovements");

            migrationBuilder.DropColumn(
                name: "DestinationSetupRequired",
                schema: "PersonnelManagement",
                table: "EmployeeMovements");
        }
    }
}
