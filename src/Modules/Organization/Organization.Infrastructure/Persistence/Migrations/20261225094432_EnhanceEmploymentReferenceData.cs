using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceEmploymentReferenceData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "EmploymentTypes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "EmploymentStatuses",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EmploymentStatusTransitions",
                schema: "Organization",
                columns: table => new
                {
                    FromStatusId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToStatusId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentStatusTransitions", x => new { x.FromStatusId, x.ToStatusId });
                    table.CheckConstraint("CK_EmploymentStatusTransitions_DistinctStatuses", "[FromStatusId] <> [ToStatusId]");
                    table.ForeignKey(
                        name: "FK_EmploymentStatusTransitions_EmploymentStatuses_FromStatusId",
                        column: x => x.FromStatusId,
                        principalSchema: "Organization",
                        principalTable: "EmploymentStatuses",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentStatusTransitions_EmploymentStatuses_ToStatusId",
                        column: x => x.ToStatusId,
                        principalSchema: "Organization",
                        principalTable: "EmploymentStatuses",
                        principalColumn: "Id");
                });

            // Backfill codes, names, descriptions and display order for existing rows before the
            // unique code index is created. Seeded records receive their friendly values; other
            // records receive a deterministic code derived from their identifier.
            migrationBuilder.Sql("""
                UPDATE [Organization].[EmploymentTypes]
                SET [Code] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000020' THEN N'PERMANENT'
                        WHEN '566f4400-022d-407a-b907-000000000021' THEN N'CONTRACTUAL'
                        WHEN '566f4400-022d-407a-b907-000000000022' THEN N'PROBATIONARY'
                        ELSE UPPER(LEFT(REPLACE(CONVERT(nvarchar(36), [Id]), N'-', N''), 30))
                    END,
                    [Name] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000020' THEN N'Permanent'
                        WHEN '566f4400-022d-407a-b907-000000000021' THEN N'Contractual'
                        WHEN '566f4400-022d-407a-b907-000000000022' THEN N'Probationary'
                        ELSE [Name]
                    END,
                    [Description] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000020' THEN N'Regular open-ended employment.'
                        WHEN '566f4400-022d-407a-b907-000000000021' THEN N'Fixed-term contractual employment.'
                        WHEN '566f4400-022d-407a-b907-000000000022' THEN N'Probationary employment pending regularization.'
                        ELSE [Description]
                    END,
                    [SortOrder] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000020' THEN 1
                        WHEN '566f4400-022d-407a-b907-000000000021' THEN 2
                        WHEN '566f4400-022d-407a-b907-000000000022' THEN 3
                        ELSE [SortOrder]
                    END;

                UPDATE [Organization].[EmploymentTypes]
                SET [NormalizedCode] = UPPER([Code]);

                UPDATE [Organization].[EmploymentStatuses]
                SET [Code] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000030' THEN N'ACTIVE'
                        WHEN '566f4400-022d-407a-b907-000000000031' THEN N'ON-LEAVE'
                        WHEN '566f4400-022d-407a-b907-000000000032' THEN N'SEPARATED'
                        ELSE UPPER(LEFT(REPLACE(CONVERT(nvarchar(36), [Id]), N'-', N''), 30))
                    END,
                    [Description] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000030' THEN N'Currently employed and active.'
                        WHEN '566f4400-022d-407a-b907-000000000031' THEN N'Temporarily on approved leave.'
                        WHEN '566f4400-022d-407a-b907-000000000032' THEN N'Employment ended or separated.'
                        ELSE [Description]
                    END,
                    [SortOrder] = CASE [Id]
                        WHEN '566f4400-022d-407a-b907-000000000030' THEN 1
                        WHEN '566f4400-022d-407a-b907-000000000031' THEN 4
                        WHEN '566f4400-022d-407a-b907-000000000032' THEN 8
                        ELSE [SortOrder]
                    END;

                UPDATE [Organization].[EmploymentStatuses]
                SET [NormalizedCode] = UPPER([Code]);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatuses_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentStatusTransitions_ToStatusId",
                schema: "Organization",
                table: "EmploymentStatusTransitions",
                column: "ToStatusId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmploymentStatusTransitions",
                schema: "Organization");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentTypes_NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropIndex(
                name: "IX_EmploymentStatuses_NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "EmploymentTypes");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "EmploymentStatuses");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "EmploymentStatuses");
        }
    }
}
