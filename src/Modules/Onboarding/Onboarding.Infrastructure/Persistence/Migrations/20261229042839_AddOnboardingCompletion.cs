using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Onboarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOnboardingCompletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [onboarding].[Tasks] SET [Status] = 1 WHERE [Status] = 0");

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                schema: "onboarding",
                table: "Records",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletedByUserId",
                schema: "onboarding",
                table: "Records",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                schema: "onboarding",
                table: "Records");

            migrationBuilder.DropColumn(
                name: "CompletedByUserId",
                schema: "onboarding",
                table: "Records");
        }
    }
}
