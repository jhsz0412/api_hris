using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Requests_Completion",
                schema: "Approvals",
                table: "Requests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutboxMessages_Outcome",
                schema: "Approvals",
                table: "OutboxMessages");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Requests_Completion",
                schema: "Approvals",
                table: "Requests",
                sql: "([Status] = 'Pending' AND [CompletedAtUtc] IS NULL) OR ([Status] IN ('Approved', 'Rejected', 'Cancelled') AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [SubmittedAtUtc])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutboxMessages_Outcome",
                schema: "Approvals",
                table: "OutboxMessages",
                sql: "[EventType] IN ('RequestApproved', 'RequestRejected', 'RequestCancelled') AND [AttemptCount] >= 0 AND ISJSON([Payload]) = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Requests_Completion",
                schema: "Approvals",
                table: "Requests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutboxMessages_Outcome",
                schema: "Approvals",
                table: "OutboxMessages");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Requests_Completion",
                schema: "Approvals",
                table: "Requests",
                sql: "([Status] = 'Pending' AND [CompletedAtUtc] IS NULL) OR ([Status] IN ('Approved', 'Rejected') AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [SubmittedAtUtc])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutboxMessages_Outcome",
                schema: "Approvals",
                table: "OutboxMessages",
                sql: "[EventType] IN ('RequestApproved', 'RequestRejected') AND [AttemptCount] >= 0 AND ISJSON([Payload]) = 1");
        }
    }
}
