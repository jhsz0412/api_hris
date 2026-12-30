using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveOvertimeCreditReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveLedgerEntries_Delta",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveDate",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpiresOn",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OvertimePolicyId",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OvertimeSourceId",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveLedgerEntries_CompanyId_OvertimeSourceId_EntryType",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                columns: new[] { "CompanyId", "OvertimeSourceId", "EntryType" },
                filter: "[OvertimeSourceId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveLedgerEntries_Delta",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                sql: "[GrantedDelta] <> 0 OR [AdjustedDelta] <> 0 OR [ReservedDelta] <> 0 OR [ConsumedDelta] <> 0 OR ([EntryType] = 'OvertimeReconciliation' AND [OvertimeSourceId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveLedgerEntries_CompanyId_OvertimeSourceId_EntryType",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveLedgerEntries_Delta",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "EffectiveDate",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "ExpiresOn",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "OvertimePolicyId",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.DropColumn(
                name: "OvertimeSourceId",
                schema: "Leave",
                table: "LeaveLedgerEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveLedgerEntries_Delta",
                schema: "Leave",
                table: "LeaveLedgerEntries",
                sql: "[GrantedDelta] <> 0 OR [AdjustedDelta] <> 0 OR [ReservedDelta] <> 0 OR [ConsumedDelta] <> 0");
        }
    }
}
