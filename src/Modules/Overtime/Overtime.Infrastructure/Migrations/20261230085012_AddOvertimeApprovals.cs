using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Overtime.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOvertimeApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ApprovalRequestId",
                schema: "overtime",
                table: "Requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AuthorizationJson",
                schema: "overtime",
                table: "Requests",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewActorId",
                schema: "overtime",
                table: "Requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReason",
                schema: "overtime",
                table: "Requests",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewTarget",
                schema: "overtime",
                table: "Requests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "overtime",
                table: "Requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedByUserId",
                schema: "overtime",
                table: "Requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovalRequestId",
                schema: "overtime",
                table: "RequestEvents",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewSnapshotJson",
                schema: "overtime",
                table: "RequestEvents",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE [overtime].[Requests]
                SET [SubmissionKey] = NEWID(), [SubmittedByUserId] = [AuthorUserId]
                WHERE [State] = 1 AND [SubmissionKey] IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovalRequestId",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "AuthorizationJson",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "ReviewActorId",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "ReviewReason",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "ReviewTarget",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                schema: "overtime",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "ApprovalRequestId",
                schema: "overtime",
                table: "RequestEvents");

            migrationBuilder.DropColumn(
                name: "ReviewSnapshotJson",
                schema: "overtime",
                table: "RequestEvents");
        }
    }
}
