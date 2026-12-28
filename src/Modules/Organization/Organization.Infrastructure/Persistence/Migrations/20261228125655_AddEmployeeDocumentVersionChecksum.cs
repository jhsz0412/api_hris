using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeDocumentVersionChecksum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContentSha256",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDocumentVersions_ContentSha256",
                schema: "Organization",
                table: "EmployeeDocumentVersions",
                column: "ContentSha256");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmployeeDocumentVersions_ContentSha256",
                schema: "Organization",
                table: "EmployeeDocumentVersions");

            migrationBuilder.DropColumn(
                name: "ContentSha256",
                schema: "Organization",
                table: "EmployeeDocumentVersions");
        }
    }
}
