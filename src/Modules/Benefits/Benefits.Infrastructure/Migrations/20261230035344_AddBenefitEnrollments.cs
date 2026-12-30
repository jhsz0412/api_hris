using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Benefits.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBenefitEnrollments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Enrollments",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanRevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanRevisionNumber = table.Column<int>(type: "int", nullable: false),
                    PlanCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PlanDefinitionJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    BenefitTypeName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    AdministrationMethod = table.Column<int>(type: "int", nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CoverageStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CoverageEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProviderReference = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    PremiumArrangement = table.Column<int>(type: "int", nullable: false),
                    EmployeePremiumAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    EmployerPremiumAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enrollments", x => x.Id);
                    table.UniqueConstraint("AK_Enrollments_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_Enrollment_Domain", "[Status] BETWEEN 1 AND 6 AND [PremiumArrangement] BETWEEN 1 AND 3 AND [PlanRevisionNumber] > 0");
                    table.ForeignKey(
                        name: "FK_Enrollments_PlanRevisions_CompanyId_PlanRevisionId",
                        columns: x => new { x.CompanyId, x.PlanRevisionId },
                        principalSchema: "benefits",
                        principalTable: "PlanRevisions",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Enrollments_Plans_CompanyId_PlanId",
                        columns: x => new { x.CompanyId, x.PlanId },
                        principalSchema: "benefits",
                        principalTable: "Plans",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnrollmentDependents",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationDependentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Relationship = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    SexCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    AdditionalPremiumAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    VerificationStatus = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_EnrollmentDependents", x => x.Id);
                    table.UniqueConstraint("AK_EnrollmentDependents_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Benefits_EnrollmentDependent_Verification", "[VerificationStatus] BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_EnrollmentDependents_Enrollments_CompanyId_EnrollmentId",
                        columns: x => new { x.CompanyId, x.EnrollmentId },
                        principalSchema: "benefits",
                        principalTable: "Enrollments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnrollmentHistory",
                schema: "benefits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Details = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnrollmentHistory", x => x.Id);
                    table.UniqueConstraint("AK_EnrollmentHistory_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_EnrollmentHistory_Enrollments_CompanyId_EnrollmentId",
                        columns: x => new { x.CompanyId, x.EnrollmentId },
                        principalSchema: "benefits",
                        principalTable: "Enrollments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentDependents_CompanyId_EnrollmentId_OrganizationDependentId",
                schema: "benefits",
                table: "EnrollmentDependents",
                columns: new[] { "CompanyId", "EnrollmentId", "OrganizationDependentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentHistory_CompanyId_EnrollmentId_OccurredAtUtc",
                schema: "benefits",
                table: "EnrollmentHistory",
                columns: new[] { "CompanyId", "EnrollmentId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_CompanyId_EmployeeId_PlanId",
                schema: "benefits",
                table: "Enrollments",
                columns: new[] { "CompanyId", "EmployeeId", "PlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_CompanyId_PlanId",
                schema: "benefits",
                table: "Enrollments",
                columns: new[] { "CompanyId", "PlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_CompanyId_PlanRevisionId",
                schema: "benefits",
                table: "Enrollments",
                columns: new[] { "CompanyId", "PlanRevisionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EnrollmentDependents",
                schema: "benefits");

            migrationBuilder.DropTable(
                name: "EnrollmentHistory",
                schema: "benefits");

            migrationBuilder.DropTable(
                name: "Enrollments",
                schema: "benefits");
        }
    }
}
