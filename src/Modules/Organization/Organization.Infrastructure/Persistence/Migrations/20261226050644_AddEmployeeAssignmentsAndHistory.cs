using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeAssignmentsAndHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeAssignments",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupervisorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EmploymentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PersonnelActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeAssignments", x => x.Id);
                    table.CheckConstraint("CK_EmployeeAssignments_EffectiveDates", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
                    table.CheckConstraint("CK_EmployeeAssignments_Supervisor", "[SupervisorEmployeeId] IS NULL OR [SupervisorEmployeeId] <> [EmployeeId]");
                    table.ForeignKey(
                        name: "FK_EmployeeAssignments_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "Organization",
                        principalTable: "Departments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeAssignments_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeAssignments_Employees_SupervisorEmployeeId",
                        column: x => x.SupervisorEmployeeId,
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeAssignments_EmploymentTypes_EmploymentTypeId",
                        column: x => x.EmploymentTypeId,
                        principalSchema: "Organization",
                        principalTable: "EmploymentTypes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeAssignments_Positions_PositionId",
                        column: x => x.PositionId,
                        principalSchema: "Organization",
                        principalTable: "Positions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EmployeeEmploymentHistories",
                schema: "Organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PreviousStatusId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NewStatusId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PersonnelActionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeEmploymentHistories", x => x.Id);
                    table.CheckConstraint("CK_EmployeeEmploymentHistories_StatusChange", "[PreviousStatusId] IS NULL OR [PreviousStatusId] <> [NewStatusId]");
                    table.ForeignKey(
                        name: "FK_EmployeeEmploymentHistories_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_NewStatusId",
                        column: x => x.NewStatusId,
                        principalSchema: "Organization",
                        principalTable: "EmploymentStatuses",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeEmploymentHistories_EmploymentStatuses_PreviousStatusId",
                        column: x => x.PreviousStatusId,
                        principalSchema: "Organization",
                        principalTable: "EmploymentStatuses",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_DepartmentId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_EmployeeId_EffectiveFrom",
                schema: "Organization",
                table: "EmployeeAssignments",
                columns: new[] { "EmployeeId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_EmploymentTypeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "EmploymentTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_PersonnelActionId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "PersonnelActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_PositionId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "PositionId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeAssignments_SupervisorEmployeeId",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "SupervisorEmployeeId");

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeAssignments_Current",
                schema: "Organization",
                table: "EmployeeAssignments",
                column: "EmployeeId",
                unique: true,
                filter: "[EffectiveTo] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_EmployeeId_EffectiveDate",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                columns: new[] { "EmployeeId", "EffectiveDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_NewStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "NewStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_PersonnelActionId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "PersonnelActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeEmploymentHistories_PreviousStatusId",
                schema: "Organization",
                table: "EmployeeEmploymentHistories",
                column: "PreviousStatusId");

            // Backfill the initial open assignment and status history for employees that
            // already existed before this phase so every employee has a current assignment.
            migrationBuilder.Sql("""
                INSERT INTO [Organization].[EmployeeAssignments]
                    ([Id], [EmployeeId], [DepartmentId], [PositionId], [SupervisorEmployeeId],
                     [EmploymentTypeId], [EffectiveFrom], [EffectiveTo], [Reason],
                     [ChangedByUserId], [PersonnelActionId], [CreatedAtUtc], [CreatedByUserId],
                     [UpdatedAtUtc], [UpdatedByUserId])
                SELECT NEWID(), e.[Id], e.[DepartmentId], e.[PositionId], e.[ReportsToEmployeeId],
                       e.[EmploymentTypeId], e.[CurrentEmploymentStartDate], NULL,
                       N'Assignment at migration. Earlier movements were not recorded.', NULL, NULL, SYSUTCDATETIME(), e.[CreatedByUserId],
                       NULL, NULL
                FROM [Organization].[Employees] AS e
                WHERE NOT EXISTS (
                    SELECT 1 FROM [Organization].[EmployeeAssignments] AS a
                    WHERE a.[EmployeeId] = e.[Id]);
                """);
            migrationBuilder.Sql("""
                INSERT INTO [Organization].[EmployeeEmploymentHistories]
                    ([Id], [EmployeeId], [PreviousStatusId], [NewStatusId], [EffectiveDate],
                     [Reason], [ChangedByUserId], [PersonnelActionId], [CreatedAtUtc], [CreatedByUserId])
                SELECT NEWID(), e.[Id], NULL, e.[EmploymentStatusId], e.[CurrentEmploymentStartDate],
                       N'Employment status at migration. Earlier transitions were not recorded.', NULL, NULL, SYSUTCDATETIME(), e.[CreatedByUserId]
                FROM [Organization].[Employees] AS e
                WHERE NOT EXISTS (
                    SELECT 1 FROM [Organization].[EmployeeEmploymentHistories] AS h
                    WHERE h.[EmployeeId] = e.[Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeAssignments",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "EmployeeEmploymentHistories",
                schema: "Organization");
        }
    }
}
