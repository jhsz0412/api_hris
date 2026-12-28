using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeRelations.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDisciplinaryActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DisciplinaryActions",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActionTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ExecutionNotes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ExecutedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryActions", x => x.Id);
                    table.UniqueConstraint("AK_DisciplinaryActions_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_DisciplinaryActions_Number", "LEN([ActionNumber]) > 0");
                    table.CheckConstraint("CK_DisciplinaryActions_Reason", "LEN([Reason]) > 0");
                    table.ForeignKey(
                        name: "FK_DisciplinaryActions_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DisciplinaryActionHistories",
                schema: "EmployeeRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Details = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DisciplinaryActionHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DisciplinaryActionHistories_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DisciplinaryActionHistories_DisciplinaryActions_CompanyId_ActionId",
                        columns: x => new { x.CompanyId, x.ActionId },
                        principalSchema: "EmployeeRelations",
                        principalTable: "DisciplinaryActions",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActionHistories_CompanyId_ActionId_OccurredAtUtc",
                schema: "EmployeeRelations",
                table: "DisciplinaryActionHistories",
                columns: new[] { "CompanyId", "ActionId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActions_CompanyId_ActionNumber",
                schema: "EmployeeRelations",
                table: "DisciplinaryActions",
                columns: new[] { "CompanyId", "ActionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DisciplinaryActions_CompanyId_EmployeeId_Status_EffectiveDate",
                schema: "EmployeeRelations",
                table: "DisciplinaryActions",
                columns: new[] { "CompanyId", "EmployeeId", "Status", "EffectiveDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DisciplinaryActionHistories",
                schema: "EmployeeRelations");

            migrationBuilder.DropTable(
                name: "DisciplinaryActions",
                schema: "EmployeeRelations");
        }
    }
}
