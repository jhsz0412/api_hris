using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserRoles_UserId_RoleId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropIndex(
                name: "IX_ServiceAccountPermissionScopes_ServiceAccountId_PermissionId_ScopeType_DepartmentId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes");

            migrationBuilder.DropIndex(
                name: "IX_Roles_NormalizedName",
                schema: "Identity",
                table: "Roles");

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Identity",
                table: "UserRoles",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Identity",
                table: "Roles",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("11111111-1111-1111-1111-111111111111"));

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Identity",
                table: "AuthenticationAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                schema: "Identity",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CompanyMemberships",
                schema: "Identity",
                columns: table => new
                {
                    PrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsService = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyMemberships", x => new { x.PrincipalId, x.CompanyId, x.IsService });
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_UserId_RoleId_CompanyId",
                schema: "Identity",
                table: "UserRoles",
                columns: new[] { "UserId", "RoleId", "CompanyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceAccountPermissionScopes_ServiceAccountId_PermissionId_CompanyId_ScopeType_DepartmentId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes",
                columns: new[] { "ServiceAccountId", "PermissionId", "CompanyId", "ScopeType", "DepartmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_CompanyId_NormalizedName",
                schema: "Identity",
                table: "Roles",
                columns: new[] { "CompanyId", "NormalizedName" },
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO [Identity].[CompanyMemberships] ([PrincipalId], [CompanyId], [IsService], [IsActive], [EmployeeId])
                SELECT u.[Id], '11111111-1111-1111-1111-111111111111', 0, 1, u.[EmployeeId] FROM [Identity].[Users] u
                WHERE NOT EXISTS (SELECT 1 FROM [Identity].[CompanyMemberships] m WHERE m.[PrincipalId] = u.[Id] AND m.[CompanyId] = '11111111-1111-1111-1111-111111111111' AND m.[IsService] = 0);
                INSERT INTO [Identity].[CompanyMemberships] ([PrincipalId], [CompanyId], [IsService], [IsActive], [EmployeeId])
                SELECT s.[Id], '11111111-1111-1111-1111-111111111111', 1, 1, NULL FROM [Identity].[ServiceAccounts] s
                WHERE NOT EXISTS (SELECT 1 FROM [Identity].[CompanyMemberships] m WHERE m.[PrincipalId] = s.[Id] AND m.[CompanyId] = '11111111-1111-1111-1111-111111111111' AND m.[IsService] = 1);
                UPDATE [Identity].[AuditLogs] SET [CompanyId] = '11111111-1111-1111-1111-111111111111' WHERE [CompanyId] IS NULL;
                UPDATE [Identity].[AuthenticationAuditLogs] SET [CompanyId] = '11111111-1111-1111-1111-111111111111' WHERE [CompanyId] IS NULL;
                """);
            // Organization's company migration must run first. These cross-module references
            // intentionally live in the migration rather than sharing another module's EF entity.
            foreach (var table in new[] { "CompanyMemberships", "UserRoles", "Roles", "ServiceAccountPermissionScopes" })
                migrationBuilder.AddForeignKey(name: $"FK_{table}_Companies_CompanyId", schema: "Identity", table: table,
                    column: "CompanyId", principalSchema: "Organization", principalTable: "Companies", principalColumn: "Id",
                    onDelete: ReferentialAction.NoAction);
            migrationBuilder.AddForeignKey(name: "FK_CompanyMemberships_Employees_CompanyId_EmployeeId", schema: "Identity", table: "CompanyMemberships",
                columns: new[] { "CompanyId", "EmployeeId" }, principalSchema: "Organization", principalTable: "Employees",
                principalColumns: new[] { "CompanyId", "Id" }, onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_CompanyMemberships_Employees_CompanyId_EmployeeId", schema: "Identity", table: "CompanyMemberships");
            foreach (var table in new[] { "CompanyMemberships", "UserRoles", "Roles", "ServiceAccountPermissionScopes" })
                migrationBuilder.DropForeignKey(name: $"FK_{table}_Companies_CompanyId", schema: "Identity", table: table);
            migrationBuilder.DropTable(
                name: "CompanyMemberships",
                schema: "Identity");

            migrationBuilder.DropIndex(
                name: "IX_UserRoles_UserId_RoleId_CompanyId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropIndex(
                name: "IX_ServiceAccountPermissionScopes_ServiceAccountId_PermissionId_CompanyId_ScopeType_DepartmentId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes");

            migrationBuilder.DropIndex(
                name: "IX_Roles_CompanyId_NormalizedName",
                schema: "Identity",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Identity",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Identity",
                table: "AuthenticationAuditLogs");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                schema: "Identity",
                table: "AuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_UserId_RoleId",
                schema: "Identity",
                table: "UserRoles",
                columns: new[] { "UserId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceAccountPermissionScopes_ServiceAccountId_PermissionId_ScopeType_DepartmentId",
                schema: "Identity",
                table: "ServiceAccountPermissionScopes",
                columns: new[] { "ServiceAccountId", "PermissionId", "ScopeType", "DepartmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_NormalizedName",
                schema: "Identity",
                table: "Roles",
                column: "NormalizedName",
                unique: true);
        }
    }
}
