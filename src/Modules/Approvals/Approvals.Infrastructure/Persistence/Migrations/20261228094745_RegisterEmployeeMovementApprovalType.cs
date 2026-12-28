using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegisterEmployeeMovementApprovalType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "Approvals",
                table: "ApplicationTypes",
                columns: new[] { "Id", "Code", "IsConsumerAvailable", "IsEnabled", "Name", "OwningModule" },
                values: new object[] { new Guid("a6300077-3285-49aa-a524-1d7c34273206"), "EMPLOYEE_MOVEMENT", false, true, "Employee Movement", "PersonnelManagement" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "Approvals",
                table: "ApplicationTypes",
                keyColumn: "Id",
                keyValue: new Guid("a6300077-3285-49aa-a524-1d7c34273206"));
        }
    }
}
