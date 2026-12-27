using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceCompanyRoleReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_UserRoles_Roles_RoleId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropIndex(
                name: "IX_UserRoles_RoleId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Roles_CompanyId_Id",
                schema: "Identity",
                table: "Roles",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_CompanyId_RoleId",
                schema: "Identity",
                table: "UserRoles",
                columns: new[] { "CompanyId", "RoleId" });

            migrationBuilder.AddForeignKey(
                name: "FK_UserRoles_Roles_CompanyId_RoleId",
                schema: "Identity",
                table: "UserRoles",
                columns: new[] { "CompanyId", "RoleId" },
                principalSchema: "Identity",
                principalTable: "Roles",
                principalColumns: new[] { "CompanyId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_UserRoles_Roles_CompanyId_RoleId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropIndex(
                name: "IX_UserRoles_CompanyId_RoleId",
                schema: "Identity",
                table: "UserRoles");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Roles_CompanyId_Id",
                schema: "Identity",
                table: "Roles");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                schema: "Identity",
                table: "UserRoles",
                column: "RoleId");

            migrationBuilder.AddForeignKey(
                name: "FK_UserRoles_Roles_RoleId",
                schema: "Identity",
                table: "UserRoles",
                column: "RoleId",
                principalSchema: "Identity",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
