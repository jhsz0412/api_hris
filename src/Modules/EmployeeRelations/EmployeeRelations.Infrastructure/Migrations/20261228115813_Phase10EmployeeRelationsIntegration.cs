using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase10EmployeeRelationsIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextSubmissionAttemptUtc",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmissionAttemptCount",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SubmissionFailure",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "EmployeeRelations",
                table: "NoticeToExplains",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextSubmissionAttemptUtc",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmissionAttemptCount",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SubmissionFailure",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NextSubmissionAttemptUtc",
                schema: "EmployeeRelations",
                table: "NoticeToExplains");

            migrationBuilder.DropColumn(
                name: "SubmissionAttemptCount",
                schema: "EmployeeRelations",
                table: "NoticeToExplains");

            migrationBuilder.DropColumn(
                name: "SubmissionFailure",
                schema: "EmployeeRelations",
                table: "NoticeToExplains");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "EmployeeRelations",
                table: "NoticeToExplains");

            migrationBuilder.DropColumn(
                name: "NextSubmissionAttemptUtc",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision");

            migrationBuilder.DropColumn(
                name: "SubmissionAttemptCount",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision");

            migrationBuilder.DropColumn(
                name: "SubmissionFailure",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "EmployeeRelations",
                table: "NoticesOfDecision");
        }
    }
}
