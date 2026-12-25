using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnhancePositionManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Name",
                schema: "Organization",
                table: "Positions",
                newName: "Title");

            migrationBuilder.RenameIndex(
                name: "IX_Positions_Name",
                schema: "Organization",
                table: "Positions",
                newName: "IX_Positions_Title");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "Organization",
                table: "Positions",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "Positions",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "Positions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "Organization",
                table: "Positions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "Organization",
                table: "Positions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "JobClassification",
                schema: "Organization",
                table: "Positions",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JobLevel",
                schema: "Organization",
                table: "Positions",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                schema: "Organization",
                table: "Positions",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "Positions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "Positions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DepartmentPositions",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorizedHeadcount = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DepartmentPositions", x => x.Id);
                    table.CheckConstraint("CK_DepartmentPositions_AuthorizedHeadcount", "[AuthorizedHeadcount] IS NULL OR ([AuthorizedHeadcount] >= 0 AND [AuthorizedHeadcount] <= 100000)");
                    table.ForeignKey(
                        name: "FK_DepartmentPositions_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "Organization",
                        principalTable: "Departments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DepartmentPositions_Positions_PositionId",
                        column: x => x.PositionId,
                        principalSchema: "Organization",
                        principalTable: "Positions",
                        principalColumn: "Id");
                });

            // Backfill codes for existing positions before the unique index is created.
            // Seeded positions receive their friendly codes; other positions receive a
            // deterministic code derived from their identifier so the migration is repeatable.
            migrationBuilder.Sql("""
                UPDATE [Organization].[Positions]
                SET [Code] = CASE
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000010' THEN N'HR-OFFICER'
                        WHEN [Id] = '566f4400-022d-407a-b907-000000000011' THEN N'MANAGER'
                        ELSE UPPER(LEFT(REPLACE(CONVERT(nvarchar(36), [Id]), N'-', N''), 30))
                    END;

                UPDATE [Organization].[Positions]
                SET [NormalizedCode] = UPPER([Code]);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Positions_NormalizedCode",
                schema: "Organization",
                table: "Positions",
                column: "NormalizedCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentPositions_DepartmentId_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                columns: new[] { "DepartmentId", "PositionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentPositions_PositionId",
                schema: "Organization",
                table: "DepartmentPositions",
                column: "PositionId");

            // Mirror the baseline assignments seeded for fresh databases so existing seeded
            // departments remain usable immediately after applying this migration.
            migrationBuilder.Sql("""
                INSERT INTO [Organization].[DepartmentPositions] ([Id], [DepartmentId], [PositionId], [AuthorizedHeadcount], [IsActive])
                SELECT seed.[Id], seed.[DepartmentId], seed.[PositionId], NULL, CAST(1 AS bit)
                FROM (VALUES
                    ('566f4400-022d-407a-b907-000000000060', '566f4400-022d-407a-b907-000000000000', '566f4400-022d-407a-b907-000000000010'),
                    ('566f4400-022d-407a-b907-000000000061', '566f4400-022d-407a-b907-000000000000', '566f4400-022d-407a-b907-000000000011'),
                    ('566f4400-022d-407a-b907-000000000062', '566f4400-022d-407a-b907-000000000001', '566f4400-022d-407a-b907-000000000010'),
                    ('566f4400-022d-407a-b907-000000000063', '566f4400-022d-407a-b907-000000000001', '566f4400-022d-407a-b907-000000000011')
                ) AS seed([Id], [DepartmentId], [PositionId])
                WHERE EXISTS (SELECT 1 FROM [Organization].[Departments] d WHERE d.[Id] = seed.[DepartmentId])
                  AND EXISTS (SELECT 1 FROM [Organization].[Positions] p WHERE p.[Id] = seed.[PositionId])
                  AND NOT EXISTS (SELECT 1 FROM [Organization].[DepartmentPositions] dp WHERE dp.[Id] = seed.[Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DepartmentPositions",
                schema: "Organization");

            migrationBuilder.DropIndex(
                name: "IX_Positions_NormalizedCode",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "JobClassification",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "JobLevel",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                schema: "Organization",
                table: "Positions");

            migrationBuilder.RenameColumn(
                name: "Title",
                schema: "Organization",
                table: "Positions",
                newName: "Name");

            migrationBuilder.RenameIndex(
                name: "IX_Positions_Title",
                schema: "Organization",
                table: "Positions",
                newName: "IX_Positions_Name");
        }
    }
}
