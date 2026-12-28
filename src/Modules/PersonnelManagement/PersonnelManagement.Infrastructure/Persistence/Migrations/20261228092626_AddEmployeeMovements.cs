using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonnelManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_EmployeeMovementTypes_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "EmployeeMovementTypes",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "EmployeeMovements",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetCompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NormalizedMovementNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovalRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExecutedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExecutedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DestinationEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeMovements", x => x.Id);
                    table.UniqueConstraint("AK_EmployeeMovements_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_EmployeeMovements_DateRange", "[EndDate] IS NULL OR [EndDate] >= [EffectiveDate]");
                    table.CheckConstraint("CK_EmployeeMovements_MovementNumber_NotEmpty", "LEN(LTRIM(RTRIM([MovementNumber]))) > 0");
                    table.ForeignKey(
                        name: "FK_EmployeeMovements_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeMovements_Companies_TargetCompanyId",
                        column: x => x.TargetCompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeMovements_EmployeeMovementTypes_CompanyId_MovementTypeId",
                        columns: x => new { x.CompanyId, x.MovementTypeId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmployeeMovementTypes",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_EmployeeMovements_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "EmployeeMovementAttachments",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsRemoved = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeMovementAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeMovementAttachments_EmployeeMovements_CompanyId_MovementId",
                        columns: x => new { x.CompanyId, x.MovementId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmployeeMovements",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "EmployeeMovementChanges",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttributeCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PreviousValueId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousValueText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PreviousDisplay = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NewValueId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NewValueText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NewDisplay = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeMovementChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeMovementChanges_EmployeeMovements_CompanyId_MovementId",
                        columns: x => new { x.CompanyId, x.MovementId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmployeeMovements",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovementAttachments_CompanyId_MovementId",
                schema: "PersonnelManagement",
                table: "EmployeeMovementAttachments",
                columns: new[] { "CompanyId", "MovementId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovementAttachments_CompanyId_StorageKey",
                schema: "PersonnelManagement",
                table: "EmployeeMovementAttachments",
                columns: new[] { "CompanyId", "StorageKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovementChanges_CompanyId_MovementId_AttributeCode",
                schema: "PersonnelManagement",
                table: "EmployeeMovementChanges",
                columns: new[] { "CompanyId", "MovementId", "AttributeCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_CompanyId_EffectiveDate",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                columns: new[] { "CompanyId", "EffectiveDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_CompanyId_EmployeeId",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_CompanyId_MovementTypeId",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                columns: new[] { "CompanyId", "MovementTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_CompanyId_NormalizedMovementNumber",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                columns: new[] { "CompanyId", "NormalizedMovementNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_CompanyId_Status",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeMovements_TargetCompanyId",
                schema: "PersonnelManagement",
                table: "EmployeeMovements",
                column: "TargetCompanyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeMovementAttachments",
                schema: "PersonnelManagement");

            migrationBuilder.DropTable(
                name: "EmployeeMovementChanges",
                schema: "PersonnelManagement");

            migrationBuilder.DropTable(
                name: "EmployeeMovements",
                schema: "PersonnelManagement");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_EmployeeMovementTypes_CompanyId_Id",
                schema: "PersonnelManagement",
                table: "EmployeeMovementTypes");
        }
    }
}
