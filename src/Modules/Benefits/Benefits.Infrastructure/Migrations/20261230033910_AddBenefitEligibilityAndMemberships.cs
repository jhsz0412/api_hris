using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Benefits.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBenefitEligibilityAndMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EligibilityExceptions",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExceptionType = table.Column<int>(type: "int", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EligibilityExceptions", x => x.Id);
                    table.UniqueConstraint("AK_EligibilityExceptions_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_EligibilityException_Type", "[ExceptionType] BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_EligibilityExceptions_Plans_CompanyId_PlanId",
                        columns: x => new { x.CompanyId, x.PlanId },
                        principalSchema: "benefits",
                        principalTable: "Plans",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StatutoryMemberships",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Program = table.Column<int>(type: "int", nullable: false),
                    GovernmentIdentificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerificationStatus = table.Column<int>(type: "int", nullable: false),
                    RegistrationReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RegistrationDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EmployerCoverageContext = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DocumentReference = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatutoryMemberships", x => x.Id);
                    table.UniqueConstraint("AK_StatutoryMemberships_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_Membership_Domain", "[Program] BETWEEN 1 AND 4 AND [VerificationStatus] BETWEEN 1 AND 4");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EligibilityExceptions_CompanyId_PlanId_EmployeeId",
                schema: "benefits",
                table: "EligibilityExceptions",
                columns: new[] { "CompanyId", "PlanId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_StatutoryMemberships_CompanyId_EmployeeId",
                schema: "benefits",
                table: "StatutoryMemberships",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_StatutoryMemberships_CompanyId_EmployeeId_Program",
                schema: "benefits",
                table: "StatutoryMemberships",
                columns: new[] { "CompanyId", "EmployeeId", "Program" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EligibilityExceptions",
                schema: "benefits");

            migrationBuilder.DropTable(
                name: "StatutoryMemberships",
                schema: "benefits");
        }
    }
}
