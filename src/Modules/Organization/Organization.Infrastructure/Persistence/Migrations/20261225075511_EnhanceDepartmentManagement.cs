using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceDepartmentManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "Organization",
                table: "Departments",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "Departments",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "Departments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Organization",
                table: "Departments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "Organization",
                table: "Departments",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                schema: "Organization",
                table: "Departments",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                schema: "Organization",
                table: "Departments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "Departments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "Departments",
                type: "uniqueidentifier",
                nullable: true);

            // Backfill codes for existing departments before the unique index is created.
            // Seeded departments receive their friendly codes; other departments receive a
            // deterministic code derived from their identifier so the migration is repeatable.
            migrationBuilder.Sql("""
                UPDATE [Organization].[Departments]
                SET [Code] = CASE
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000000' THEN N'HR'
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000001' THEN N'ADMIN'
                        ELSE UPPER(LEFT(REPLACE(CONVERT(nvarchar(36), [Id]), N'-', N''), 30))
                    END,
                    [Description] = CASE
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000000'
                            THEN N'Manages recruitment, employee relations, benefits and personnel records.'
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000001'
                            THEN N'General administration, facilities and executive support.'
                        ELSE [Description]
                    END,
                    [SortOrder] = CASE
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000000' THEN 1
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000001' THEN 2
                        ELSE [SortOrder]
                    END;

                UPDATE [Organization].[Departments]
                SET [NormalizedCode] = UPPER([Code]);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                column: "DepartmentHeadEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_NormalizedCode",
                schema: "Organization",
                table: "Departments",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                column: "ParentDepartmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments",
                column: "ParentDepartmentId",
                principalSchema: "Organization",
                principalTable: "Departments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Employees_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments",
                column: "DepartmentHeadEmployeeId",
                principalSchema: "Organization",
                principalTable: "Employees",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Employees_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_NormalizedCode",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "DepartmentHeadEmployeeId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "ParentDepartmentId",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "Departments");
        }
    }
}
