using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegisterEmploymentContractApprovalType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "Approvals",
                table: "ApplicationTypes",
                columns: new[] { "Id", "Code", "IsConsumerAvailable", "IsEnabled", "Name", "OwningModule" },
                values: new object[] { new Guid("a6300077-3285-49aa-a524-1d7c34273205"), "EMPLOYMENT_CONTRACT", false, true, "Employment Contract", "PersonnelManagement" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "Approvals",
                table: "ApplicationTypes",
                keyColumn: "Id",
                keyValue: new Guid("a6300077-3285-49aa-a524-1d7c34273205"));
        }
    }
}
