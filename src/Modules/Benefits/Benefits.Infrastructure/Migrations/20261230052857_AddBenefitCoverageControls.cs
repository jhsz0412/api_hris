using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Benefits.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBenefitCoverageControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Benefits_Type_AdministrationMethod",
                schema: "benefits",
                table: "Types");

            migrationBuilder.AddColumn<DateOnly>(
                name: "CoverageEndDate",
                schema: "benefits",
                table: "EnrollmentDependents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CoverageLimit",
                schema: "benefits",
                table: "EnrollmentDependents",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CoverageStartDate",
                schema: "benefits",
                table: "EnrollmentDependents",
                type: "date",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Benefits_Type_AdministrationMethod",
                schema: "benefits",
                table: "Types",
                sql: "[AdministrationMethod] BETWEEN 1 AND 7");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Benefits_Type_AdministrationMethod",
                schema: "benefits",
                table: "Types");

            migrationBuilder.DropColumn(
                name: "CoverageEndDate",
                schema: "benefits",
                table: "EnrollmentDependents");

            migrationBuilder.DropColumn(
                name: "CoverageLimit",
                schema: "benefits",
                table: "EnrollmentDependents");

            migrationBuilder.DropColumn(
                name: "CoverageStartDate",
                schema: "benefits",
                table: "EnrollmentDependents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Benefits_Type_AdministrationMethod",
                schema: "benefits",
                table: "Types",
                sql: "[AdministrationMethod] BETWEEN 1 AND 5");
        }
    }
}
