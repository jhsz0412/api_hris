using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Approvals");

            migrationBuilder.CreateTable(
                name: "ApplicationTypes",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OwningModule = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsConsumerAvailable = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Workflows",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    ApprovalMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaximumLevels = table.Column<int>(type: "int", nullable: false),
                    CoverageMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflows", x => x.Id);
                    table.UniqueConstraint("AK_Workflows_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.UniqueConstraint("AK_Workflows_CompanyId_Id_ApplicationTypeId_Version", x => new { x.CompanyId, x.Id, x.ApplicationTypeId, x.Version });
                    table.UniqueConstraint("AK_Workflows_CompanyId_Id_CoverageMode", x => new { x.CompanyId, x.Id, x.CoverageMode });
                    table.CheckConstraint("CK_Workflows_EffectiveDates", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
                    table.CheckConstraint("CK_Workflows_Limits", "[Version] > 0 AND [MaximumLevels] > 0");
                    table.CheckConstraint("CK_Workflows_Modes", "[ApprovalMode] IN ('Sequential', 'Parallel') AND [CoverageMode] IN ('Employees', 'Departments', 'AllEmployees')");
                    table.ForeignKey(
                        name: "FK_Workflows_ApplicationTypes_ApplicationTypeId",
                        column: x => x.ApplicationTypeId,
                        principalSchema: "Approvals",
                        principalTable: "ApplicationTypes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Workflows_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Requests",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicationTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicantEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowVersion = table.Column<int>(type: "int", nullable: false),
                    ApprovalModeSnapshot = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    DecisionCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Requests", x => x.Id);
                    table.UniqueConstraint("AK_Requests_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Requests_Completion", "([Status] = 'Pending' AND [CompletedAtUtc] IS NULL) OR ([Status] IN ('Approved', 'Rejected') AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [SubmittedAtUtc])");
                    table.CheckConstraint("CK_Requests_DecisionCount", "[DecisionCount] >= 0");
                    table.CheckConstraint("CK_Requests_Mode", "[ApprovalModeSnapshot] IN ('Sequential', 'Parallel')");
                    table.ForeignKey(
                        name: "FK_Requests_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Requests_Employees_CompanyId_ApplicantEmployeeId",
                        columns: x => new { x.CompanyId, x.ApplicantEmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_Requests_Workflows_CompanyId_WorkflowId_ApplicationTypeId_WorkflowVersion",
                        columns: x => new { x.CompanyId, x.WorkflowId, x.ApplicationTypeId, x.WorkflowVersion },
                        principalSchema: "Approvals",
                        principalTable: "Workflows",
                        principalColumns: new[] { "CompanyId", "Id", "ApplicationTypeId", "Version" });
                });

            migrationBuilder.CreateTable(
                name: "WorkflowCoverage",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CoverageMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowCoverage", x => x.Id);
                    table.CheckConstraint("CK_WorkflowCoverage_Shape", "([CoverageMode] = 'Employees' AND [EmployeeId] IS NOT NULL AND [DepartmentId] IS NULL) OR ([CoverageMode] = 'Departments' AND [DepartmentId] IS NOT NULL AND [EmployeeId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_WorkflowCoverage_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WorkflowCoverage_Departments_CompanyId_DepartmentId",
                        columns: x => new { x.CompanyId, x.DepartmentId },
                        principalSchema: "Organization",
                        principalTable: "Departments",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_WorkflowCoverage_Employees_CompanyId_EmployeeId",
                        columns: x => new { x.CompanyId, x.EmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_WorkflowCoverage_Workflows_CompanyId_WorkflowId_CoverageMode",
                        columns: x => new { x.CompanyId, x.WorkflowId, x.CoverageMode },
                        principalSchema: "Approvals",
                        principalTable: "Workflows",
                        principalColumns: new[] { "CompanyId", "Id", "CoverageMode" });
                });

            migrationBuilder.CreateTable(
                name: "WorkflowLevels",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LevelNumber = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    CompletionRule = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AllowSelfApproval = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowLevels", x => x.Id);
                    table.UniqueConstraint("AK_WorkflowLevels_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_WorkflowLevels_CompletionRule", "[CompletionRule] IN ('AnyOne', 'AllRequired')");
                    table.CheckConstraint("CK_WorkflowLevels_LevelNumber", "[LevelNumber] > 0");
                    table.ForeignKey(
                        name: "FK_WorkflowLevels_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WorkflowLevels_Workflows_CompanyId_WorkflowId",
                        columns: x => new { x.CompanyId, x.WorkflowId },
                        principalSchema: "Approvals",
                        principalTable: "Workflows",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                    table.CheckConstraint("CK_OutboxMessages_Outcome", "[EventType] IN ('RequestApproved', 'RequestRejected') AND [AttemptCount] >= 0 AND ISJSON([Payload]) = 1");
                    table.ForeignKey(
                        name: "FK_OutboxMessages_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OutboxMessages_Requests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "Approvals",
                        principalTable: "Requests",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "RequestLevels",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LevelNumber = table.Column<int>(type: "int", nullable: false),
                    NameSnapshot = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    CompletionRuleSnapshot = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AllowSelfApprovalSnapshot = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestLevels", x => x.Id);
                    table.UniqueConstraint("AK_RequestLevels_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_RequestLevels_CompletionRule", "[CompletionRuleSnapshot] IN ('AnyOne', 'AllRequired')");
                    table.CheckConstraint("CK_RequestLevels_LevelNumber", "[LevelNumber] > 0");
                    table.CheckConstraint("CK_RequestLevels_Status", "[Status] IN ('Waiting', 'Active', 'Approved', 'Rejected', 'Closed')");
                    table.ForeignKey(
                        name: "FK_RequestLevels_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RequestLevels_Requests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "Approvals",
                        principalTable: "Requests",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "WorkflowApprovers",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowLevelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApproverEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowApprovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkflowApprovers_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WorkflowApprovers_Employees_CompanyId_ApproverEmployeeId",
                        columns: x => new { x.CompanyId, x.ApproverEmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_WorkflowApprovers_WorkflowLevels_CompanyId_WorkflowLevelId",
                        columns: x => new { x.CompanyId, x.WorkflowLevelId },
                        principalSchema: "Approvals",
                        principalTable: "WorkflowLevels",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "Tasks",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestLevelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApproverEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DecisionAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tasks", x => x.Id);
                    table.UniqueConstraint("AK_Tasks_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.CheckConstraint("CK_Tasks_Decision", "([Status] IN ('Waiting', 'Pending', 'Closed') AND [DecisionAtUtc] IS NULL AND [Comment] IS NULL) OR ([Status] IN ('Approved', 'Rejected') AND [DecisionAtUtc] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Tasks_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Tasks_Employees_CompanyId_ApproverEmployeeId",
                        columns: x => new { x.CompanyId, x.ApproverEmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_Tasks_RequestLevels_CompanyId_RequestLevelId",
                        columns: x => new { x.CompanyId, x.RequestLevelId },
                        principalSchema: "Approvals",
                        principalTable: "RequestLevels",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "AuditEvents",
                schema: "Approvals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkflowId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LevelNumber = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvents", x => x.Id);
                    table.CheckConstraint("CK_AuditEvents_LevelNumber", "[LevelNumber] IS NULL OR [LevelNumber] > 0");
                    table.ForeignKey(
                        name: "FK_AuditEvents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "Organization",
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AuditEvents_Employees_CompanyId_ActorEmployeeId",
                        columns: x => new { x.CompanyId, x.ActorEmployeeId },
                        principalSchema: "Organization",
                        principalTable: "Employees",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_AuditEvents_Requests_CompanyId_RequestId",
                        columns: x => new { x.CompanyId, x.RequestId },
                        principalSchema: "Approvals",
                        principalTable: "Requests",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_AuditEvents_Tasks_CompanyId_TaskId",
                        columns: x => new { x.CompanyId, x.TaskId },
                        principalSchema: "Approvals",
                        principalTable: "Tasks",
                        principalColumns: new[] { "CompanyId", "Id" });
                    table.ForeignKey(
                        name: "FK_AuditEvents_Workflows_CompanyId_WorkflowId",
                        columns: x => new { x.CompanyId, x.WorkflowId },
                        principalSchema: "Approvals",
                        principalTable: "Workflows",
                        principalColumns: new[] { "CompanyId", "Id" });
                });

            migrationBuilder.InsertData(
                schema: "Approvals",
                table: "ApplicationTypes",
                columns: new[] { "Id", "Code", "IsConsumerAvailable", "IsEnabled", "Name", "OwningModule" },
                values: new object[,]
                {
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273201"), "OVERTIME", false, true, "Overtime", "Overtime" },
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273202"), "LEAVE", false, true, "Leave", "Leave" },
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273203"), "OFFICIAL_BUSINESS", false, true, "Official Business", "OfficialBusiness" },
                    { new Guid("a6300077-3285-49aa-a524-1d7c34273204"), "CHANGE_SCHEDULE", false, true, "Change Schedule", "Scheduling" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApplicationTypes_Code",
                schema: "Approvals",
                table: "ApplicationTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CompanyId_ActorEmployeeId",
                schema: "Approvals",
                table: "AuditEvents",
                columns: new[] { "CompanyId", "ActorEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CompanyId_CorrelationId_OccurredAtUtc",
                schema: "Approvals",
                table: "AuditEvents",
                columns: new[] { "CompanyId", "CorrelationId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CompanyId_RequestId",
                schema: "Approvals",
                table: "AuditEvents",
                columns: new[] { "CompanyId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CompanyId_TaskId",
                schema: "Approvals",
                table: "AuditEvents",
                columns: new[] { "CompanyId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CompanyId_WorkflowId",
                schema: "Approvals",
                table: "AuditEvents",
                columns: new[] { "CompanyId", "WorkflowId" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_CompanyId_RequestId",
                schema: "Approvals",
                table: "OutboxMessages",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_OccurredAtUtc",
                schema: "Approvals",
                table: "OutboxMessages",
                column: "OccurredAtUtc",
                filter: "[ProcessedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RequestLevels_CompanyId_RequestId_LevelNumber",
                schema: "Approvals",
                table: "RequestLevels",
                columns: new[] { "CompanyId", "RequestId", "LevelNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Requests_CompanyId_ApplicantEmployeeId",
                schema: "Approvals",
                table: "Requests",
                columns: new[] { "CompanyId", "ApplicantEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Requests_CompanyId_ApplicationTypeId_SourceRecordId_SubmittedAtUtc",
                schema: "Approvals",
                table: "Requests",
                columns: new[] { "CompanyId", "ApplicationTypeId", "SourceRecordId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Requests_CompanyId_SubmissionKey",
                schema: "Approvals",
                table: "Requests",
                columns: new[] { "CompanyId", "SubmissionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Requests_CompanyId_WorkflowId_ApplicationTypeId_WorkflowVersion",
                schema: "Approvals",
                table: "Requests",
                columns: new[] { "CompanyId", "WorkflowId", "ApplicationTypeId", "WorkflowVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_CompanyId_ApproverEmployeeId_Status",
                schema: "Approvals",
                table: "Tasks",
                columns: new[] { "CompanyId", "ApproverEmployeeId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_CompanyId_RequestLevelId_ApproverEmployeeId",
                schema: "Approvals",
                table: "Tasks",
                columns: new[] { "CompanyId", "RequestLevelId", "ApproverEmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowApprovers_CompanyId_ApproverEmployeeId",
                schema: "Approvals",
                table: "WorkflowApprovers",
                columns: new[] { "CompanyId", "ApproverEmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowApprovers_CompanyId_WorkflowLevelId_ApproverEmployeeId",
                schema: "Approvals",
                table: "WorkflowApprovers",
                columns: new[] { "CompanyId", "WorkflowLevelId", "ApproverEmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowCoverage_CompanyId_DepartmentId",
                schema: "Approvals",
                table: "WorkflowCoverage",
                columns: new[] { "CompanyId", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowCoverage_CompanyId_EmployeeId",
                schema: "Approvals",
                table: "WorkflowCoverage",
                columns: new[] { "CompanyId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowCoverage_CompanyId_WorkflowId_CoverageMode",
                schema: "Approvals",
                table: "WorkflowCoverage",
                columns: new[] { "CompanyId", "WorkflowId", "CoverageMode" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowCoverage_CompanyId_WorkflowId_DepartmentId",
                schema: "Approvals",
                table: "WorkflowCoverage",
                columns: new[] { "CompanyId", "WorkflowId", "DepartmentId" },
                unique: true,
                filter: "[DepartmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowCoverage_CompanyId_WorkflowId_EmployeeId",
                schema: "Approvals",
                table: "WorkflowCoverage",
                columns: new[] { "CompanyId", "WorkflowId", "EmployeeId" },
                unique: true,
                filter: "[EmployeeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowLevels_CompanyId_WorkflowId_LevelNumber",
                schema: "Approvals",
                table: "WorkflowLevels",
                columns: new[] { "CompanyId", "WorkflowId", "LevelNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workflows_ApplicationTypeId",
                schema: "Approvals",
                table: "Workflows",
                column: "ApplicationTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_Workflows_CompanyId_ApplicationTypeId_Code_Version",
                schema: "Approvals",
                table: "Workflows",
                columns: new[] { "CompanyId", "ApplicationTypeId", "Code", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workflows_CompanyId_ApplicationTypeId_IsActive_EffectiveFrom",
                schema: "Approvals",
                table: "Workflows",
                columns: new[] { "CompanyId", "ApplicationTypeId", "IsActive", "EffectiveFrom" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditEvents",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "OutboxMessages",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "WorkflowApprovers",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "WorkflowCoverage",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "Tasks",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "WorkflowLevels",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "RequestLevels",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "Requests",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "Workflows",
                schema: "Approvals");

            migrationBuilder.DropTable(
                name: "ApplicationTypes",
                schema: "Approvals");
        }
    }
}
