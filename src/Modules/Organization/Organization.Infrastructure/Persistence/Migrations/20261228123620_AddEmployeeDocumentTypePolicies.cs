using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeDocumentTypePolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AllowedExtensions",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: ".pdf,.jpg,.jpeg,.png,.docx");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "OTHER");

            migrationBuilder.AddColumn<long>(
                name: "MaxFileSizeBytes",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresExpiration",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ValidityPeriodDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE [Organization].[EmployeeDocumentTypes]
                SET [Category] = CASE [NormalizedCode]
                    WHEN 'BIRTH-CERT' THEN 'GOVERNMENT'
                    WHEN 'APPOINTMENT' THEN 'PERSONNEL-ACTIONS'
                    WHEN 'EMPLOYMENT-CONTRACT' THEN 'EMPLOYMENT'
                    WHEN 'PDS' THEN 'PERSONAL'
                    WHEN 'DIPLOMA' THEN 'EDUCATIONAL'
                    WHEN 'TOR' THEN 'EDUCATIONAL'
                    WHEN 'PROFESSIONAL-LICENSE' THEN 'GOVERNMENT'
                    WHEN 'CLEARANCE' THEN 'PRE-EMPLOYMENT'
                    WHEN 'TRAINING-CERT' THEN 'TRAINING'
                    ELSE 'OTHER'
                END
                WHERE [Category] = 'OTHER'
                    AND [NormalizedCode] IN (
                        'BIRTH-CERT', 'APPOINTMENT', 'EMPLOYMENT-CONTRACT', 'PDS',
                        'DIPLOMA', 'TOR', 'PROFESSIONAL-LICENSE', 'CLEARANCE', 'TRAINING-CERT'
                    );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowedExtensions",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "MaxFileSizeBytes",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "RequiresExpiration",
                schema: "Organization",
                table: "EmployeeDocumentTypes");

            migrationBuilder.DropColumn(
                name: "ValidityPeriodDays",
                schema: "Organization",
                table: "EmployeeDocumentTypes");
        }
    }
}
