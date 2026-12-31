using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotApprovedLeavePaidClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SubmittedPaidLeave",
                schema: "Leave",
                table: "LeaveApplications",
                type: "bit",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubmittedPaidLeave",
                schema: "Leave",
                table: "LeaveApplications");
        }
    }
}
