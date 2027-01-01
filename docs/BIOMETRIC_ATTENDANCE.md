# Biometric employee mapping and raw attendance

## Biometrics Data inspection

The existing raw attendance route, menu and read grant are reusable. The Organization ownership registry and Timekeeping's composite employee foreign key already support company-isolated matching. The previous setup sample covers two administrator punches on December 28, while the API supports employee and date filters with single-company access. The enhancement uses the existing importer and tables for an opt-in employee roster sample and adds filtering, sorting and summaries to the existing page.

This foundation lets HR record a biometrics ID per employee and stores immutable raw biometric punch transactions for later timekeeping features. It covers employee Biometrics IDs, raw attendance persistence, company-scoped read APIs, development-only simulation data, and the source abstraction intended for a future ZKBioTime integration.

This phase does **not** implement DTR calculations, attendance corrections, overtime, lateness, undertime, payroll, or live ZKBioTime synchronization. Raw punches are stored as received; they are not interpreted as worked time.

## Employee Biometrics IDs

`Organization.Domain.Entities.Employee.BiometricsId` is a nullable `nvarchar(50)` column on `Organization.Employees`. It is managed through the existing employee create and update endpoints and therefore uses the existing employee write permissions (`employees.manage` and `employees.private`) and row-version checks.

Rules:

- Values are trimmed on save, optional, and limited to 50 characters. Blank input is stored as `null`.
- Leading zeros are preserved. The value is always stored and compared as a string, never converted to a number.
- Values are unique within a company through the filtered unique index `IX_Employees_CompanyId_BiometricsId` on `(CompanyId, BiometricsId)` where `BiometricsId IS NOT NULL`. Two companies may use the same value independently.
- Every first assignment appends a row to `Organization.EmployeeBiometricIdAssignments` (`Id, CompanyId, EmployeeId, BiometricsId, AssignedAtUtc, AssignedByUserId`). Assigning the same ID to the same employee again does not add a duplicate row.
- The assignment registry is append-only. A biometrics ID previously assigned to another employee in the same company cannot be reused, even after it is cleared from that employee, changed, or the employee is archived. Reusing an ID for the same employee (for example after clearing and re-entering it) is allowed and does not duplicate history.
- The persistence guard rejects modifications or deletions of `EmployeeBiometricIdAssignments` rows, including in setup scope.
- Employee saves are audited by the existing Organization audit mechanism, which records the acting user, action and modified field names without recording the Biometrics ID value. The ownership history table stores the ID values and assigned user for traceability.
- The employee directory search matches Biometrics ID in addition to employee number and name. Employee responses include the optional `biometricsId`.

Rejected writes return a conflict-style business error rather than partially updating the tracked employee. Validation is performed against a detached candidate first.

## Raw attendance storage

`Timekeeping.Infrastructure.Persistence.TimekeepingDbContext` owns the `Timekeeping` SQL schema. Its main table is `Timekeeping.time_in_out`, which keeps the source field names from ZKBioTime alongside multi-company and normalized metadata:

| Column | Type | Notes |
| --- | --- | --- |
| `company_id` | `uniqueidentifier` | Owning company. Part of the primary key and every index. |
| `source_system` | `nvarchar(50)` | Source system name, for example `Simulation` or a future `ZKBioTime` adapter. Part of the primary key. |
| `source_instance` | `nvarchar(100)` | Distinguishes servers/instances within a source system. Part of the primary key. |
| `source_transaction_id` | `nvarchar(100)` | Stable source transaction identity. Part of the primary key. |
| `id` | `bigint NULL` | ZKBioTime record `id`, mapped to `SourceRecordId`. Not the local key. |
| `emp_code` | `nvarchar(50)` | Raw biometric employee code captured from the device. |
| `punch_time` | `datetime2` | Original local punch timestamp from the source. |
| `punch_state` | `nvarchar(20)` | Source punch state, for example `0` Check In, `1` Check Out. |
| `verify_type` | `nvarchar(20) NULL` | Source verification type. |
| `work_code` | `nvarchar(50) NULL` | Source work code. |
| `terminal_sn` | `nvarchar(100) NULL` | Device serial number. |
| `terminal_alias` | `nvarchar(100) NULL` | Device alias. |
| `area_alias` | `nvarchar(100) NULL` | Device area alias. |
| `upload_time` | `datetime2 NULL` | Source upload timestamp. |
| `source_time_zone_id` | `nvarchar(100)` | Explicit IANA/Windows system time zone ID used to normalize this transaction. |
| `punch_time_utc` | `datetime2` | `punch_time` converted to UTC with `source_time_zone_id`. |
| `imported_at_utc` | `datetime2` | Import timestamp from the injected `TimeProvider`. |
| `employee_id` | `uniqueidentifier NULL` | Matched Organization employee, or null when unresolved. |

Constraints and indexes:

- Primary key and unique source identity: `(company_id, source_system, source_instance, source_transaction_id)`. This enforces duplicate protection per company and source instance and makes imports idempotent.
- Index `(company_id, emp_code, punch_time)` supports historical raw-code lookup and date filtering.
- Index `(company_id, employee_id, punch_time_utc)` supports employee-scoped UTC queries.
- Index `(company_id, punch_time)` supports company date filters and ordering.
- Foreign key `company_id` to `Organization.Companies(Id)` and nullable composite foreign key `(company_id, employee_id)` to `Organization.Employees(CompanyId, Id)` with no-action delete behavior. Reference tables are excluded from Timekeeping migrations.

Raw transactions are immutable. `TimekeepingDbContext` rejects any `Modified` or `Deleted` raw transaction in `SaveChanges`/`SaveChangesAsync`, including in setup scope. New rows require setup scope or explicit company write access. The repository only adds or reads rows; there is no update or delete API. Historical `employee_id` values are never rewritten by later imports.

### Time zone normalization

The import contract requires an explicit `source_time_zone_id` per source batch. The original `punch_time` is stored unchanged as an unspecified local wall-clock value for audit and display. `punch_time_utc` is calculated with `TimeZoneInfo.ConvertTimeToUtc` using the declared source time zone. Missing, unknown or invalid time zone IDs and local times that are invalid in that zone are rejected.

Company records also carry a configured time zone, returned by the options endpoint for display context. Imports use the source batch's declared time zone rather than silently assuming the server or browser time zone.

## Mapping raw punches to employees

Matching runs during import for a single company:

1. `emp_code` is trimmed. Matching is exact and ordinal (case-sensitive) against non-null `Employee.BiometricsId` values in the same company through `ITimekeepingOrganizationDirectory.ResolveBiometricEmployeesAsync`.
2. If a match exists, the new raw row stores that employee's ID in `employee_id`. Multiple punches for the same code all point to the employee.
3. If no match exists, the row is still imported with `employee_id = null` and remains unresolved. It never matches an employee in another company.
4. Existing rows are skipped when their `(company_id, source_system, source_instance, source_transaction_id)` already exists, and duplicate identities within the same batch are also skipped. Because existing rows are skipped, an earlier resolved or unresolved mapping is preserved; later changes to employee Biometrics IDs do not rewrite history.
5. Uniqueness of `Employee.BiometricsId` within a company guarantees at most one matched employee per code. Matching is deliberately exact rather than fuzzy: no trimming/case-folding of employee IDs beyond the already normalized stored strings and trimmed source code.

## Sources, import, and future ZKBioTime integration

The source boundary is `Timekeeping.Application.IRawAttendanceSource`:

```csharp
Task<RawAttendanceSourceBatch[]> ReadAsync(Guid companyId, CancellationToken ct);
```

A batch carries `SourceSystem`, `SourceInstance`, `SourceTimeZoneId` and records with `SourceRecordId`, `EmpCode`, `PunchTime`, `PunchState`, `VerifyType`, `WorkCode`, `TerminalSn`, `TerminalAlias`, `AreaAlias`, `UploadTime` and `SourceTransactionId`.

The initial implementation, `LocalRawAttendanceSource`, reads the company's existing rows from the local temporary `Timekeeping.time_in_out` table and groups them into batches by source identity and time zone. It is a placeholder for exercising the import pipeline and local data; it is not an external device client.

`RawAttendanceImportService` accepts an `IRawAttendanceSource` and applies the same validation, time-zone conversion, duplicate checks and company-scoped matching regardless of the source. Its entry points are:

- `ImportAsync(companyId, ct)` — reads batches from the configured source and imports them.
- `ImportAsync(companyId, batches, ct)` — imports supplied batches, aggregating counts.
- `ImportBatchAsync(companyId, batch, ct)` — validates, deduplicates, matches and saves a single batch, returning `Imported`, `Skipped`, `Matched` and `Unmatched` counts.

Future ZKBioTime integration should implement `IRawAttendanceSource` (or feed batches from a ZKBioTime client/HTTP poller) for each company and source instance. The source adapter should map the ZKBioTime transaction API's fields to the record contract, preserve the device's original local `punch_time`, supply an explicit source time zone, and derive a stable `source_transaction_id` (or use the source record `id` plus a source key). Mapping to `Organization.Employees` should continue to go through the Organization application contract rather than querying `OrganizationDbContext` from Timekeeping. The API reference for the source fields is the [ZKBioTime transaction API](https://zkbiotime.xmzkteco.com/docs/api-docs/transaction_api.html). Live synchronization, scheduling, retries and device configuration are intentionally left for the future integration.

## Development-only simulation seeding

Run full DatabaseSetup with `--seed-biometric-samples` and set `DOTNET_ENVIRONMENT=Development` (or `ASPNETCORE_ENVIRONMENT=Development`) to generate sample punches. Normal setup and reference-only initialization skip this step. The sample runs after the employee, Identity and scheduling setup steps.

The sample uses company-local work dates December 1–16, 2026. Active companies use published shifts, including overnight shifts. Unpublished dates use the company workweek and holidays with an 08:00–17:00 sample day. Where a workweek is absent, Monday through Friday applies. Approved leave work dates and shifts with existing real punches are skipped. An overnight checkout can fall on the following calendar date.

Existing biometric IDs are preserved. The allocator gives eligible employees without IDs a stable employee-derived code and checks current and historical owners in the company. The system administrator's linked employments and the default administrator record are excluded. Punches use `Simulation` / `sample-december-2026`, canonical states `0` and `1`, deterministic timing variation and stable company-scoped transaction identifiers. Existing punches, including legacy simulation rows, retain their original values.

## Read API and access rules

`GET /api/timekeeping/attendance` accepts `employeeId`, `search` (employee name, number or Biometrics ID), `departmentId`, inclusive `fromDate` and `toDate`, `punchKind`, `device`, `mapping`, `dataSource`, `sort`, `page` and `pageSize`. Date filters use the original punch date. Supported sorts are `Newest`, `Oldest` and `BiometricsId`, with stable source identity as the final tie-breaker. The response returns individual rows and totals across the filtered result before pagination. States beyond Time In and Time Out remain visible with their original value. The `/options` endpoint returns scoped employee, department and device choices.

Both endpoints require `timekeeping.attendance.read` and one authorized selected company. Unmatched records are visible only with company-wide employee scope. Department, employee and text searches operate on visible Organization employments. Company and department labels use current Organization data, while punch mapping uses the stored employee ID. Filtering and summaries apply the same authorization scope as the rows.

## Frontend

Open **Timekeeping → Biometrics Data** or `/timekeeping/attendance`. Setup renames the existing default menu item in place. The workspace shows each raw punch with its employee mapping, company and department, source-local date and time, verification type, device and source. Sample rows are labeled. The table offers employee search, company, department, date, punch state, device, mapping and source filters, plus server-side sorting and pagination.

## Migrations, verification and non-goals

Additive migrations:

- Organization: `20261228053605_AddEmployeeBiometricIds` (`AddEmployeeBiometricIds`) adds the nullable `BiometricsId` column, filtered company uniqueness index and append-only `EmployeeBiometricIdAssignments` table/indexes.
- Timekeeping: `20261228053612_InitialTimekeeping` (`InitialTimekeeping`) creates the `Timekeeping` schema, audit log table and immutable raw `time_in_out` table with its constraints and indexes.

Apply them with the setup console or `dotnet ef database update` after review using [Migration and database setup](FRESH_MIGRATION_AND_DATABASE_SETUP.md). Do not regenerate or rewrite applied migrations.

Focused coverage lives in `tests/HrisSys.IntegrationTests/BiometricAttendanceTests.cs` (uniqueness, leading zeros, reuse prevention, history, matching, duplicate transactions, historical mapping, seeding, timezone normalization, idempotency and company isolation), `tests/HrisSys.ApiTests/TimekeepingAttendanceApiTests.cs` (HTTP access, own/team/department/global scopes, filters, pagination, simulated labels, options and company isolation), and `ui_hris/src/features/timekeeping/raw-attendance-logs.test.tsx` plus employee tests for Biometrics ID display/search.

### December 2026 sample verification

In disposable SQL Server LocalDB, default setup and reference-only setup with the sample flag produced no samples. The first opted-in run generated 984 punches for all 41 eligible employees on the 12 applicable weekdays from December 1 through December 16. MAIN contributed 480 punches, COMPANY1 264, and COMPANY2 240. All 492 Time In and 492 Time Out punches joined to the correct company employment and biometric code. The linked administrator was excluded and Manila timestamps converted to UTC correctly.

A second opted-in run inserted zero punches and skipped the 984 existing source identities. All 242 table row counts, the complete sample rows and a pre-existing real-source fixture remained identical. EF found no pending model changes for Organization, Timekeeping, Navigation, Scheduling or Leave. The existing idempotent Timekeeping migration script generated successfully.

The backend Release build and 316 tests passed, including 142 integration tests. SQL Server regression coverage checks simulated overnight punches, existing real punches and summaries computed before pagination. The API suite also exercises the Attendance Applications endpoints and approval outcomes.

Out of scope for this foundation: daily time record calculations, attendance corrections or approvals, overtime, lateness/undertime, payroll integration, biometric device enrollment, and live ZKBioTime polling or synchronization.
## Attendance Applications implementation inventory

Timekeeping already owns immutable company-scoped raw biometric transactions and a published expected-work reader. Attendance applications can reference both without writing punches or producing a DTR. Organization resolves the selected company employment and existing Own, Team, Department and Organization scopes.

Leave owns CTO time-off filing, reservation, consumption and reversal. Overtime owns the credit source, conversion policy, verification and disposition. Scheduling owns Change Schedule approval and revision publication. The existing Change Schedule request covers one work date. Multi-date filing belongs in Scheduling. The Attendance Applications workspace will provide entry points to these owners.

Centralized Approvals already has source authorization, idempotent submissions, durable outcomes and an existing Official Business registration. Private evidence can reuse Employee Files version references. The six Timekeeping-owned types need their own approval source and approved snapshots. Approved Leave coverage and read-only Overtime references can be reused for conflict checks.

### Phase 1 workspaces and lifecycle

Attendance Applications and My Attendance Applications use the same Timekeeping workspace. The application number, filing date, employment and department come from the selected company and server. Drafts keep versioned edits, append-only history and authorized Employee Files version references. CTO and Change Schedule open their source workspaces.

The `ATTENDANCE_APPLICATION` Centralized Approvals registration routes enabled Timekeeping-owned filing types. Submissions persist a stable key before routing. Recovery retries that key and the source checks the active lease. Approval outcomes validate the company, application, applicant and cycle before saving the state and receipt together. Type-specific rules enable filing as each type is implemented.

### Phase 2 overtime-funded CTO

My Attendance Applications reads the employee's existing CTO credit accounts and transaction history with the Attendance mine and Leave balance permissions. Usage and source references come from the Leave ledger and Overtime disposition snapshots. A common recorded conversion is required for account-level hour totals. Periods with mixed conversion rates show the available day units.

CTO filing continues in My Leave. The filing marker keeps CTO tied to a published work schedule and an account funded exclusively by Overtime CTO. The normal Leave submission, reservation, approval and reversal paths enforce the same transactional balance and expiration rules.

### Phase 3 multi-date Change Schedule

The existing Scheduling application supports a range of up to 31 dates. Select only the rows to change, compare current and proposed schedules, and optionally attach authorized Employee Files versions. The existing approval cycle applies all proposed revisions in one company transaction. Adjacent work, open overtime, leave and other pending changes are checked. A stale source revision blocks the entire change and keeps the original publication history.

### Phase 4 DTR corrections

One work date can have several correction lines for missing or incorrect in, out or break punches. Validation uses company-local timestamps, the published shift and matching raw evidence. Approval writes a separate authorization with the requested values, original punch references and approval ID. An authorized cancellation retains the snapshot and records the reason in history. The raw punch table remains append-only.

### Phase 5 attendance exceptions

Tardiness previews use an explicitly tagged time-in punch, the published shift and its grace settings. Undertime previews compute requested remaining working minutes from the proposed time out and published working intervals. A tagged time-out punch is shown when available. Leave overlaps block filing. Approval records the exception and evidence for later processing.

### Phase 6 Official Business

Official Business uses the existing `OFFICIAL_BUSINESS` approval type. Full-day, half-day and hourly previews use published working intervals, excluding unpaid breaks. Approval records authorized offsite minutes and the visit details. Company administrators can configure a category list under `AttendanceCategories:<company-id>:OfficialBusiness` in application configuration.

### Phase 7 Remote Work

Remote Work uses the Attendance Application approval workflow and retains the published shifts, planned spans, breaks and requested minutes in its authorization. The preview supports a date range with one planned time pattern, applies explicit overnight day offsets and checks active leave, overtime and attendance application conflicts. An eligible employment and applicable published shifts are required. Company administrators can configure categories under `AttendanceCategories:<company-id>:RemoteWork`.

### Phase 8 Rest Day Work and workspaces

Rest Day Work uses an explicitly published rest day, a planned interval with an overnight option, and integer break minutes. Existing overtime, active leave and adjacent published working shifts are checked before submission. A request that requires overtime authorization links to the existing Overtime workspace after approval. Overtime owns the separate filing, verification and compensation process.

Run DatabaseSetup to synchronize the Timekeeping menu. Staff can filter company applications by employee and department and open the approved exception calendar and pending approval summary. The calendar displays counts by published work date. My Attendance Applications is listed under Employee Self-Service.

### Phase 9 Reconciliation and source history

Employee 201 and Offboarding read attendance application summaries through the existing Timekeeping read grant and employee scope. Reasons and files are available only through the authorized application detail and Employee Files checks. Scheduling clearance also checks submitted, under-approval and returned attendance applications for the departing employment.

Leave and Overtime check active work authorizations during related filing. An approved Rest Day Work application flagged for overtime permits a separate overtime request within its approved interval. The Overtime policy, approval and verification stages still apply.

The internal `IAttendanceAuthorizationReader` returns active authorizations for one company employment and date window, including the approval reference and original submitted snapshot. Cancellation removes an authorization from that read contract and the exception calendar while preserving the original record and cancellation event. Payroll and Timekeeping calculations remain deferred.

Configure and activate the company approval workflows for `ATTENDANCE_APPLICATION` and `OFFICIAL_BUSINESS` in Centralized Approvals before accepting submissions. Use the existing approval registrations for Leave CTO and Change Schedule.

The Timekeeping migration script was generated in idempotent mode. EF reported no pending model changes for Timekeeping, Scheduling, Leave, Overtime, Approvals, Organization or Navigation. Two full DatabaseSetup runs on a disposable SQL Server LocalDB verified the attendance migrations and Timekeeping navigation and preserved the row counts of 242 tables.

Release verification passed 74 unit, 141 integration, 98 API and 2 architecture tests. Frontend lint, production build and all 212 tests passed.
