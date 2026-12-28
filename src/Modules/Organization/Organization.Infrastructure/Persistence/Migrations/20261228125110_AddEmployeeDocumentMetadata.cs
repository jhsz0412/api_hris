using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeDocumentMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "IssueDate",
                schema: "Organization",
                table: "EmployeeDocuments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuingAuthority",
                schema: "Organization",
                table: "EmployeeDocuments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Remarks",
                schema: "Organization",
                table: "EmployeeDocuments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IssueDate",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropColumn(
                name: "IssuingAuthority",
                schema: "Organization",
                table: "EmployeeDocuments");

            migrationBuilder.DropColumn(
                name: "Remarks",
                schema: "Organization",
                table: "EmployeeDocuments");
        }
    }
}
