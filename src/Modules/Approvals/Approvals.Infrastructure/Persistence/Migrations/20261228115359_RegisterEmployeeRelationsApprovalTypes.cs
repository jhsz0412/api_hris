using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegisterEmployeeRelationsApprovalTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "Approvals",
                table: "ApplicationTypes",
                columns: new[] { "Id", "Code", "IsConsumerAvailable", "IsEnabled", "Name", "OwningModule" },
                values: new object[,]
                {
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273207"), "NOTICE_TO_EXPLAIN", false, true, "Notice to Explain", "EmployeeRelations" },
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273208"), "NOTICE_OF_DECISION", false, true, "Notice of Decision", "EmployeeRelations" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "Approvals",
                table: "ApplicationTypes",
                keyColumn: "Id",
                keyValue: new Guid("a6300077-3285-49aa-a524-1d7c34273207"));

            migrationBuilder.DeleteData(
                schema: "Approvals",
                table: "ApplicationTypes",
                keyColumn: "Id",
                keyValue: new Guid("a6300077-3285-49aa-a524-1d7c34273208"));
        }
    }
}
