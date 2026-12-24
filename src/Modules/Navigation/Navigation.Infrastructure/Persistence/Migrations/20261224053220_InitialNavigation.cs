using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Navigation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialNavigation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Navigation");

            migrationBuilder.CreateTable(
                name: "MenuSections",
                schema: "Navigation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuSections", x => x.Id);
                    table.CheckConstraint("CK_MenuSections_SortOrder", "[SortOrder] >= 0");
                });

            migrationBuilder.CreateTable(
                name: "NavigationAuditLogs",
                schema: "Navigation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OldValues = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NewValues = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PerformedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NavigationAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MenuItems",
                schema: "Navigation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    MenuSectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParentMenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Icon = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Route = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ExternalUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    MenuType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PermissionMatchMode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsVisible = table.Column<bool>(type: "bit", nullable: false),
                    IsSearchable = table.Column<bool>(type: "bit", nullable: false),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    OpenInNewTab = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItems", x => x.Id);
                    table.CheckConstraint("CK_MenuItems_ParentSelf", "[ParentMenuItemId] IS NULL OR [ParentMenuItemId] <> [Id]");
                    table.CheckConstraint("CK_MenuItems_SortOrder", "[SortOrder] >= 0");
                    table.CheckConstraint("CK_MenuItems_Target", "([MenuType] = 'Group' AND [Route] IS NULL AND [ExternalUrl] IS NULL AND [OpenInNewTab] = 0) OR ([MenuType] = 'InternalLink' AND [Route] IS NOT NULL AND [ExternalUrl] IS NULL) OR ([MenuType] = 'ExternalLink' AND [Route] IS NULL AND [ExternalUrl] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MenuItems_MenuItems_ParentMenuItemId",
                        column: x => x.ParentMenuItemId,
                        principalSchema: "Navigation",
                        principalTable: "MenuItems",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MenuItems_MenuSections_MenuSectionId",
                        column: x => x.MenuSectionId,
                        principalSchema: "Navigation",
                        principalTable: "MenuSections",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MenuItemPermissions",
                schema: "Navigation",
                columns: table => new
                {
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermissionCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemPermissions", x => new { x.MenuItemId, x.PermissionCode });
                    table.ForeignKey(
                        name: "FK_MenuItemPermissions_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalSchema: "Navigation",
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItems_Code",
                schema: "Navigation",
                table: "MenuItems",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuItems_MenuSectionId_ParentMenuItemId_SortOrder",
                schema: "Navigation",
                table: "MenuItems",
                columns: new[] { "MenuSectionId", "ParentMenuItemId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItems_ParentMenuItemId",
                schema: "Navigation",
                table: "MenuItems",
                column: "ParentMenuItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuSections_Code",
                schema: "Navigation",
                table: "MenuSections",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NavigationAuditLogs_EntityType_EntityId_PerformedAtUtc",
                schema: "Navigation",
                table: "NavigationAuditLogs",
                columns: new[] { "EntityType", "EntityId", "PerformedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NavigationAuditLogs_PerformedAtUtc",
                schema: "Navigation",
                table: "NavigationAuditLogs",
                column: "PerformedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenuItemPermissions",
                schema: "Navigation");

            migrationBuilder.DropTable(
                name: "NavigationAuditLogs",
                schema: "Navigation");

            migrationBuilder.DropTable(
                name: "MenuItems",
                schema: "Navigation");

            migrationBuilder.DropTable(
                name: "MenuSections",
                schema: "Navigation");
        }
    }
}
