using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Benefits.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBenefitEntitlements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Entitlements",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Unit = table.Column<int>(type: "int", nullable: false),
                    PeriodType = table.Column<int>(type: "int", nullable: false),
                    PeriodAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: false),
                    ProrateByDays = table.Column<bool>(type: "bit", nullable: false),
                    AllowsCarryover = table.Column<bool>(type: "bit", nullable: false),
                    MaxCarryoverAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CarryoverExpiryDays = table.Column<int>(type: "int", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Entitlements", x => x.Id);
                    table.UniqueConstraint("AK_Entitlements_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_Entitlement_Domain", "[Unit] BETWEEN 1 AND 2 AND [PeriodType] BETWEEN 1 AND 5 AND [PeriodAmount] > 0 AND [MaxCarryoverAmount] >= 0 AND [EffectiveTo] >= [EffectiveFrom]");
                    table.ForeignKey(
                        name: "FK_Entitlements_Enrollments_CompanyId_EnrollmentId",
                        columns: x => new { x.CompanyId, x.EnrollmentId },
                        principalSchema: "benefits",
                        principalTable: "Enrollments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EntitlementPeriods",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntitlementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GrantAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntitlementPeriods", x => x.Id);
                    table.UniqueConstraint("AK_EntitlementPeriods_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_EntitlementPeriod_Domain", "[Status] BETWEEN 1 AND 2 AND [PeriodAmount] >= 0 AND [GrantAmount] >= 0 AND [PeriodEndDate] >= [PeriodStartDate]");
                    table.ForeignKey(
                        name: "FK_EntitlementPeriods_Entitlements_CompanyId_EntitlementId",
                        columns: x => new { x.CompanyId, x.EntitlementId },
                        principalSchema: "benefits",
                        principalTable: "Entitlements",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LedgerEntries",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntitlementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryType = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SourceReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RelatedEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerEntries", x => x.Id);
                    table.UniqueConstraint("AK_LedgerEntries_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_LedgerEntry_Domain", "[EntryType] BETWEEN 1 AND 8 AND [Amount] <> 0");
                    table.ForeignKey(
                        name: "FK_LedgerEntries_EntitlementPeriods_CompanyId_PeriodId",
                        columns: x => new { x.CompanyId, x.PeriodId },
                        principalSchema: "benefits",
                        principalTable: "EntitlementPeriods",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LedgerEntries_Entitlements_CompanyId_EntitlementId",
                        columns: x => new { x.CompanyId, x.EntitlementId },
                        principalSchema: "benefits",
                        principalTable: "Entitlements",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EntitlementPeriods_CompanyId_EntitlementId_PeriodStartDate",
                schema: "benefits",
                table: "EntitlementPeriods",
                columns: new[] { "CompanyId", "EntitlementId", "PeriodStartDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Entitlements_CompanyId_Code",
                schema: "benefits",
                table: "Entitlements",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Entitlements_CompanyId_EmployeeId",
                schema: "benefits",
                table: "Entitlements",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Entitlements_CompanyId_EnrollmentId",
                schema: "benefits",
                table: "Entitlements",
                columns: new[] { "CompanyId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Entitlements_CompanyId_PlanId",
                schema: "benefits",
                table: "Entitlements",
                columns: new[] { "CompanyId", "PlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_CompanyId_EntitlementId_OccurredAtUtc",
                schema: "benefits",
                table: "LedgerEntries",
                columns: new[] { "CompanyId", "EntitlementId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_CompanyId_IdempotencyKey",
                schema: "benefits",
                table: "LedgerEntries",
                columns: new[] { "CompanyId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_CompanyId_PeriodId",
                schema: "benefits",
                table: "LedgerEntries",
                columns: new[] { "CompanyId", "PeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_CompanyId_RelatedEntryId",
                schema: "benefits",
                table: "LedgerEntries",
                columns: new[] { "CompanyId", "RelatedEntryId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LedgerEntries",
                schema: "benefits");

            migrationBuilder.DropTable(
                name: "EntitlementPeriods",
                schema: "benefits");

            migrationBuilder.DropTable(
                name: "Entitlements",
                schema: "benefits");
        }
    }
}
