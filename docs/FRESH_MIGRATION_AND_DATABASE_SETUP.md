# Migration and database setup

Use the existing additive migrations for both a fresh database and an upgrade. Never delete applied migrations, regenerate the baseline, or drop an existing database to install multi-company support. API startup does not apply migrations.

## Prerequisites

Use Windows CMD, the .NET 10 SDK from `global.json`, EF Core CLI 10, and SQL Server. Run commands from `C:\Development\HrisSys`. Configure the API signing key using the backend README. The setup console uses environment variables and its copied appsettings; verify its connection target separately from API user secrets.

For an existing installation, back up the database and verify recovery before the maintenance window. Stop application writes during the upgrade. Review the generated SQL before execution.

## Review schema changes without applying them

```cmd
cd /d C:\Development\HrisSys
dotnet build HrisSys.slnx -c Release
if not exist artifacts mkdir artifacts
dotnet ef migrations script --idempotent --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure -s src\HrisSys.Api -o artifacts\organization-upgrade.sql
dotnet ef migrations script --idempotent --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure -s src\HrisSys.Api -o artifacts\identity-upgrade.sql
dotnet ef migrations script --idempotent --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure -s src\HrisSys.Api -o artifacts\navigation-upgrade.sql
dotnet ef migrations script --idempotent --context ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api -o artifacts\approvals-upgrade.sql
dotnet ef migrations script --idempotent --context LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api -o artifacts\leave-upgrade.sql
dotnet ef migrations script --idempotent --context SchedulingDbContext -p src\Modules\Scheduling\Scheduling.Infrastructure -s src\HrisSys.Api -o artifacts\scheduling-upgrade.sql
dotnet ef migrations script --idempotent --context TimekeepingDbContext -p src\Modules\Timekeeping\Timekeeping.Infrastructure -s src\HrisSys.Api -o artifacts\timekeeping-upgrade.sql
dotnet ef migrations script --idempotent --context PersonnelManagementDbContext -p src\Modules\PersonnelManagement\PersonnelManagement.Infrastructure -s src\HrisSys.Api -o artifacts\personnel-management-upgrade.sql
```

Generating scripts for review requires no target database connection. Organization precedes Identity, Approvals, Leave, Scheduling, Timekeeping and Personnel Management because those contexts reference Organization records. Navigation follows Identity. Scheduling runs after Leave because Scheduling owns the shared working calendar. Review Timekeeping on a fresh database before approving: it creates the `Timekeeping` schema and `time_in_out` with cross-schema references to `Organization.Companies` and `Organization.Employees`. Review Personnel Management on a fresh database before approving: it creates the `PersonnelManagement` schema with company-scoped reference tables referencing `Organization.Companies`, then `EmploymentContracts` referencing `Organization.Companies`, `Organization.Employees` and `ContractTypes`.

## Migration inventory and dependency order

Keep each migration in its owning Infrastructure project. Setup applies Organization, Identity, Navigation, Approvals, Leave, Scheduling, Timekeeping and Personnel Management in that order.

| Context | Migration sequence |
| --- | --- |
| Organization | `20261224033305_InitialOrganization`, `20261225075511_EnhanceDepartmentManagement`, `20261225083844_EnhancePositionManagement`, `20261225094432_EnhanceEmploymentReferenceData`, `20261226042332_AddEmployeeProfilePhoto`, `20261226050644_AddEmployeeAssignmentsAndHistory`, `20261226061311_AddEmployeeProfileRecords`, `20261226064039_AddEmployeeProfessionalBackgroundRecords`, `20261226071518_AddEmployeeDocumentManagement`, `20261226103201_AddCompanyOwnershipAndSharedPersons`, `20261227052335_AddCompanyLogoUrl`, `20261228053605_AddEmployeeBiometricIds` |
| Identity | `20261224033144_InitialIdentity`, `20261225065426_AddAuditRetentionPolicy`, `20261226103057_AddCompanyAccess`, `20261226153144_EnforceCompanyRoleReferences` |
| Navigation | `20261224053220_InitialNavigation` |
| Approvals | `20261227140901_InitialApprovals`, `20261227143246_AddWorkflowManagement`, `20261227145403_AddApprovalExecution`, `20261227150711_AddApprovalOutcomeDelivery` |
| Leave | `20261227161516_InitialLeave`, `20261227164707_AddLeaveBalances`, `20261227183332_AddLeaveApplicationDrafts`, `20261227184312_AddLeaveApprovalIntegration`, `20261227185109_AddLeaveAdministration`, `20261228035313_SnapshotLeaveScheduleIntervals` |
| Scheduling | `20261227192022_InitialScheduling`, `20261227192446_AddSchedulePatterns`, `20261227193029_AddPublishedEmployeeSchedules`, `20261228033639_MoveCompanyCalendarToScheduling`, `20261228034417_AddScheduleChangeApplications` |
| Timekeeping | `20261228053612_InitialTimekeeping` |
| PersonnelManagement | `20261228073138_InitialPersonnelManagement`, `20261228075241_AddEmploymentContracts`, `20261228084232_CompleteContractDrafts` |

`InitialApprovals` creates the Approvals schema and seeds four application types. `AddWorkflowManagement` adds stable workflow keys for revisions and archive state. `AddApprovalExecution` permits cancellation in the request and outbox constraints. `AddApprovalOutcomeDelivery` adds retry scheduling and expiring leases for the outbox. DatabaseSetup also registers the Approvals permissions and menu. See [the consumer integration contract](APPROVALS_INTEGRATION.md).

`InitialLeave` creates the `Leave` schema with leave types, employment-type eligibility overrides, company workweeks, holidays and audit logs. It references Organization employment types by `(CompanyId, EmploymentTypeId)` and must run after Organization. Later Leave migrations add balances, application drafts, approval integration, administration and snapshot intervals. DatabaseSetup also registers the Leave permissions and menu items. See [leave management](LEAVE_MANAGEMENT.md).

`InitialScheduling` creates the Scheduling schema and later Scheduling migrations add patterns, published schedules, move the company working calendar into Scheduling, and add schedule-change applications. Scheduling references Organization employment and company records.

`AddEmployeeBiometricIds` adds nullable `BiometricsId` (`nvarchar(50)`) to `Organization.Employees`, a filtered unique index per company, and the append-only `EmployeeBiometricIdAssignments` ownership/history table with its filtered unique index per company. Existing employee IDs and data are unchanged.

`InitialTimekeeping` creates the `Timekeeping` schema with audit logs and the immutable raw `time_in_out` table. It stores source fields from ZKBioTime (`id`, `emp_code`, `punch_time`, `punch_state`, `verify_type`, `work_code`, `terminal_sn`, `terminal_alias`, `area_alias`, `upload_time`) plus `company_id`, nullable matched `employee_id`, `source_system`, `source_instance`, `source_transaction_id`, `source_time_zone_id`, normalized `punch_time_utc` and `imported_at_utc`. The composite primary key and unique source identity enforce idempotency per `(company_id, source_system, source_instance, source_transaction_id)`. Indexes cover `(company_id, emp_code, punch_time)`, `(company_id, employee_id, punch_time_utc)` and `(company_id, punch_time)`. It references `Organization.Companies` and nullable `(CompanyId, EmployeeId)` employee records and must run after Organization. The table is append-only; no update or delete path is exposed.

`InitialPersonnelManagement` creates the `PersonnelManagement` schema with `ContractTypes`, `EmployeeMovementTypes` and `AuditLogs`. The reference tables have cross-schema company foreign keys to `Organization.Companies`, a check constraint for non-empty code/name, a unique `(CompanyId, NormalizedCode)` index and an index on `(CompanyId, IsActive)`. DatabaseSetup seeds six default contract types and nine default employee movement types for every existing company idempotently; existing codes and customizations are preserved. `AddEmploymentContracts` adds the `EmploymentContracts` table, an alternate unique key `AK_ContractTypes_CompanyId_Id` on `ContractTypes`, composite foreign keys to `ContractTypes(CompanyId, Id)` and `Organization.Employees(CompanyId, Id)`, check constraints for contract numbers and date/probation rules, a unique `(CompanyId, NormalizedContractNumber)` index and supporting company/employee/type/status indexes. `CompleteContractDrafts` adds contractual fields, private attachment metadata, immutable revision snapshots and company-scoped department/position/predecessor references. It backfills version 1 snapshots for existing contracts and leaves those older contracts non-primary (no primary designation existed previously); new requests default to primary. It does not modify employment assignments. Existing reference rows and customizations are unchanged. See [personnel management](PERSONNEL_MANAGEMENT.md).

`AddCompanyAccess` backfills existing users and service accounts into the default company, adds company ownership to role and service permission records, and creates company memberships. `EnforceCompanyRoleReferences` makes user-role references company-consistent. `AddCompanyOwnershipAndSharedPersons` adds company ownership to Organization records and shared person identities. `AddCompanyLogoUrl` adds nullable logo storage metadata only; logo bytes use the private file storage configured by `Documents:StoragePath`. The migrations are additive and retain existing IDs. Do not rename, delete or rewrite migrations already applied to a database.

## Upgrade an existing installation

Set the intended connection in this CMD window, then run the existing setup program. The following command applies migrations and synchronizes reference data; it is provided for an operator to execute after review.

```cmd
cd /d C:\Development\HrisSys
set "ConnectionStrings__HrisSys=Server=localhost;Database=HrisSysDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only
```

The default-company backfill preserves existing primary keys, employee links, documents and history. Legacy company-owned records and role grants map to company `11111111-1111-1111-1111-111111111111`. Organization scope now means the selected company, never all companies. The System Administrator role is synchronized to every registered permission, including `identity.group.read`, `identity.group.write` and `timekeeping.attendance.read`, so the bootstrap administrator has full access to active companies. Legacy grants on other roles remain company-scoped and are not widened into group oversight. Repeating setup must not duplicate memberships. Seeding is additive, so an existing database keeps any additional departments, positions, employees, existing Biometrics IDs, biometric ID ownership history or reference customizations already present; only a fresh database receives the minimal default organization. See [multi-company boundaries](MULTI_COMPANY.md) for compatibility and permission rules and [biometric attendance](BIOMETRIC_ATTENDANCE.md) for raw attendance rules.

Do not use a fresh initial migration to upgrade an existing database. EF migration history controls which additive operations run; the backfill also guards existing rows.

Group administration is part of the default System Administrator role. Normal seeding and `--reference-only` grant `identity.group.read` and `identity.group.write` alongside all other registered permissions, giving the bootstrap administrator full access across active companies. Company administrators remain company-scoped unless oversight is explicitly assigned. The following flag is retained for compatibility with existing scripts; it performs the same idempotent synchronization and is no longer required:

```cmd
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only --grant-group-administrator
```

## Initialize a fresh database

Use a new database name in the connection string. Existing migrations create the complete schema in dependency order; no migration files need to be regenerated.

```cmd
cd /d C:\Development\HrisSys
set "HRIS_ADMIN_PASSWORD=<your-unique-password>"
dotnet run --project src\HrisSys.DatabaseSetup
set "HRIS_ADMIN_PASSWORD="
```

The password is required only when creating the first administrator. Setup seeds default-company reference records plus one connected minimal organization: company `DEFAULT` (Default Company), department `ADMIN` (Administration), position `MANAGER` (Manager) linked to it, employee `ADMIN-001` (System Administrator) with its initial assignment and status history, one System Administrator role with all registered permissions including group oversight and attendance read, and one `ADMINISTRATOR` user connected to that employee and default company. It also seeds Navigation menus, including **Raw Attendance Logs**, and seeds default contract types and employee movement types for every company. A full setup run adds the client organization chart (companies `MAIN`, `COMPANY1` and `COMPANY2`, 41 employees with departments, positions and reporting lines) and one `Employee`-role account per employee with default password `Hris@123!!Hris`. `--reference-only` skips this step and does not reset existing accounts. See [default data seeding](DEFAULT_DATA_SEEDING.md).

Development simulation data is created only during a full setup run when the environment is explicitly `Development` (`ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT` set to `Development`; unset or any other value is treated as Production). `--reference-only` returns before this step. In Development, if `ADMIN-001` has no Biometrics ID and sample ID `000123` is not owned by another employee or assignment, setup assigns it and imports two simulated raw punches on fixed date `2026-12-28` at `07:55:00` (Check In) and `17:05:00` (Check Out), `source_system = Simulation`, under `Asia/Manila`. Seeding is idempotent, never overwrites an existing Biometrics ID, and never runs in Production. Reruns preserve existing passwords, custom permissions, metadata, menu customizations and biometric assignments. See [biometric attendance](BIOMETRIC_ATTENDANCE.md).

## Verify

```cmd
dotnet ef migrations has-pending-model-changes --context OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context SchedulingDbContext -p src\Modules\Scheduling\Scheduling.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context TimekeepingDbContext -p src\Modules\Timekeeping\Timekeeping.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes --context PersonnelManagementDbContext -p src\Modules\PersonnelManagement\PersonnelManagement.Infrastructure -s src\HrisSys.Api
dotnet test HrisSys.slnx -c Release --no-build --filter "Category!=SqlServer"
```

Tests tagged `Category=SqlServer` cover Identity, Organization, Navigation, Approvals, Leave, Scheduling and Timekeeping using disposable LocalDB databases.

```cmd
dotnet test tests\HrisSys.IntegrationTests -c Release --no-build --filter "Category=SqlServer"
```

After deployment, sign in, select the default company, verify administrator access and record counts, and check a second company's isolation before granting staff access. Open **Raw Attendance Logs** to confirm raw rows load read-only and remain company-scoped. Rollback requires the reviewed recovery plan; a schema downgrade can discard newly created company/employment or raw attendance data.
