using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MoveCompanyCalendarToScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HolidayWorkAuthorized",
                schema: "Scheduling",
                table: "EmployeeScheduleDays",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FirstEffectiveFrom",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CompanyHolidays",
                schema: "Scheduling",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyHolidays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompanyHolidays_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CompanyWorkweeks",
                schema: "Scheduling",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Monday = table.Column<bool>(type: "bit", nullable: false),
                    Tuesday = table.Column<bool>(type: "bit", nullable: false),
                    Wednesday = table.Column<bool>(type: "bit", nullable: false),
                    Thursday = table.Column<bool>(type: "bit", nullable: false),
                    Friday = table.Column<bool>(type: "bit", nullable: false),
                    Saturday = table.Column<bool>(type: "bit", nullable: false),
                    Sunday = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyWorkweeks", x => x.CompanyId);
                    table.CheckConstraint("CK_SchedulingWorkweek_Days", "[Monday] = 1 OR [Tuesday] = 1 OR [Wednesday] = 1 OR [Thursday] = 1 OR [Friday] = 1 OR [Saturday] = 1 OR [Sunday] = 1");
                    table.ForeignKey(
                        name: "FK_CompanyWorkweeks_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyHolidays_CompanyId_Date",
                schema: "Scheduling",
                table: "CompanyHolidays",
                columns: new[] { "CompanyId", "Date" },
                unique: true);

            migrationBuilder.Sql("""
                UPDATE [Scheduling].[EmployeeScheduleAssignments]
                SET [FirstEffectiveFrom] = [EffectiveFrom] WHERE [FirstEffectiveFrom] IS NULL;

                IF OBJECT_ID(N'[Leave].[CompanyWorkweeks]', 'U') IS NOT NULL
                BEGIN
                    INSERT INTO [Scheduling].[CompanyWorkweeks]
                        ([CompanyId], [Monday], [Tuesday], [Wednesday], [Thursday], [Friday], [Saturday], [Sunday],
                         [CreatedAtUtc], [CreatedByUserId], [UpdatedAtUtc], [UpdatedByUserId])
                    SELECT s.[CompanyId], s.[Monday], s.[Tuesday], s.[Wednesday], s.[Thursday], s.[Friday],
                           s.[Saturday], s.[Sunday], s.[CreatedAtUtc], s.[CreatedByUserId], s.[UpdatedAtUtc], s.[UpdatedByUserId]
                    FROM [Leave].[CompanyWorkweeks] s WITH (TABLOCKX, HOLDLOCK)
                    WHERE NOT EXISTS (SELECT 1 FROM [Scheduling].[CompanyWorkweeks] t WHERE t.[CompanyId] = s.[CompanyId]);

                    EXEC(N'CREATE OR ALTER TRIGGER [Leave].[RejectLegacyWorkweekWrites] ON [Leave].[CompanyWorkweeks]
                        AFTER INSERT, UPDATE, DELETE AS
                        THROW 51004, ''Scheduling owns the company workweek.'', 1;');
                END;

                IF OBJECT_ID(N'[Leave].[LeaveHolidays]', 'U') IS NOT NULL
                BEGIN
                    INSERT INTO [Scheduling].[CompanyHolidays]
                        ([Id], [CompanyId], [Date], [Name], [CreatedAtUtc], [CreatedByUserId], [UpdatedAtUtc], [UpdatedByUserId])
                    SELECT s.[Id], s.[CompanyId], s.[Date], s.[Name], s.[CreatedAtUtc], s.[CreatedByUserId], s.[UpdatedAtUtc], s.[UpdatedByUserId]
                    FROM [Leave].[LeaveHolidays] s WITH (TABLOCKX, HOLDLOCK)
                    WHERE NOT EXISTS (SELECT 1 FROM [Scheduling].[CompanyHolidays] t WHERE t.[Id] = s.[Id]
                        OR (t.[CompanyId] = s.[CompanyId] AND t.[Date] = s.[Date]));

                    EXEC(N'CREATE OR ALTER TRIGGER [Leave].[RejectLegacyHolidayWrites] ON [Leave].[LeaveHolidays]
                        AFTER INSERT, UPDATE, DELETE AS
                        THROW 51004, ''Scheduling owns company holidays.'', 1;');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [Leave].[RejectLegacyWorkweekWrites], [Leave].[RejectLegacyHolidayWrites];");
            migrationBuilder.DropTable(
                name: "CompanyHolidays",
                schema: "Scheduling");

            migrationBuilder.DropTable(
                name: "CompanyWorkweeks",
                schema: "Scheduling");

            migrationBuilder.DropColumn(
                name: "HolidayWorkAuthorized",
                schema: "Scheduling",
                table: "EmployeeScheduleDays");

            migrationBuilder.DropColumn(
                name: "FirstEffectiveFrom",
                schema: "Scheduling",
                table: "EmployeeScheduleAssignments");
        }
    }
}
