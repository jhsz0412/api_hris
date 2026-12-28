using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonnelManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ActivatedDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovalRequestId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "SignedAttachmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SignedByUserId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmissionKey",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedByUserId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupersededByContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TerminationDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TerminationReason",
                schema: "PersonnelManagement",
                table: "EmploymentContracts",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ContractApprovalReceipts",
                schema: "PersonnelManagement",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractApprovalReceipts", x => x.EventId);
                    table.ForeignKey(
                        name: "FK_ContractApprovalReceipts_EmploymentContracts_CompanyId_ContractId",
                        columns: x => new { x.CompanyId, x.ContractId },
                        principalSchema: "PersonnelManagement",
                        principalTable: "EmploymentContracts",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractApprovalReceipts_CompanyId_ContractId_SubmissionKey_RequestId",
                schema: "PersonnelManagement",
                table: "ContractApprovalReceipts",
                columns: new[] { "CompanyId", "ContractId", "SubmissionKey", "RequestId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractApprovalReceipts",
                schema: "PersonnelManagement");

            migrationBuilder.DropColumn(
                name: "ActivatedDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "ApprovalRequestId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SignedAttachmentId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SignedByUserId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SubmissionKey",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "SupersededByContractId",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "TerminationDate",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");

            migrationBuilder.DropColumn(
                name: "TerminationReason",
                schema: "PersonnelManagement",
                table: "EmploymentContracts");
        }
    }
}
