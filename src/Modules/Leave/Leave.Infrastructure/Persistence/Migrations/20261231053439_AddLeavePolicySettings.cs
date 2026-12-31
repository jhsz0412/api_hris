using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Leave.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeavePolicySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowFullDay",
                schema: "Leave",
                table: "LeaveTypes",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowHalfDay",
                schema: "Leave",
                table: "LeaveTypes",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowHourly",
                schema: "Leave",
                table: "LeaveTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "AnnualEntitlementDays",
                schema: "Leave",
                table: "LeaveTypes",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CreditExpirationDays",
                schema: "Leave",
                table: "LeaveTypes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CreditMethod",
                schema: "Leave",
                table: "LeaveTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "JobClassification",
                schema: "Leave",
                table: "LeaveTypes",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaximumAdvanceDays",
                schema: "Leave",
                table: "LeaveTypes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaximumCarryoverDays",
                schema: "Leave",
                table: "LeaveTypes",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinimumTenureMonths",
                schema: "Leave",
                table: "LeaveTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowFullDay",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "AllowHalfDay",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "AllowHourly",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "AnnualEntitlementDays",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "CreditExpirationDays",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "CreditMethod",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "JobClassification",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "MaximumAdvanceDays",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "MaximumCarryoverDays",
                schema: "Leave",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "MinimumTenureMonths",
                schema: "Leave",
                table: "LeaveTypes");
        }
    }
}
