using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                schema: "Approvals",
                table: "Workflows",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkflowKey",
                schema: "Approvals",
                table: "Workflows",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'
                    WITH RevisionKeys AS (
                        SELECT [Id], FIRST_VALUE([Id]) OVER (
                            PARTITION BY [CompanyId], [ApplicationTypeId], [Code] ORDER BY [Version]
                        ) AS [StableId]
                        FROM [Approvals].[Workflows]
                    )
                    UPDATE workflow SET [WorkflowKey] = keys.[StableId]
                    FROM [Approvals].[Workflows] workflow
                    JOIN RevisionKeys keys ON workflow.[Id] = keys.[Id];
                ');
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "WorkflowKey",
                schema: "Approvals",
                table: "Workflows",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workflows_CompanyId_WorkflowKey_Version",
                schema: "Approvals",
                table: "Workflows",
                columns: new[] { "CompanyId", "WorkflowKey", "Version" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Workflows_Archived",
                schema: "Approvals",
                table: "Workflows",
                sql: "[IsArchived] = 0 OR [IsActive] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Workflows_CompanyId_WorkflowKey_Version",
                schema: "Approvals",
                table: "Workflows");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Workflows_Archived",
                schema: "Approvals",
                table: "Workflows");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                schema: "Approvals",
                table: "Workflows");

            migrationBuilder.DropColumn(
                name: "WorkflowKey",
                schema: "Approvals",
                table: "Workflows");
        }
    }
}
