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

`SimulationAttendanceSeeder` in `Timekeeping.Infrastructure.RawAttendanceSources.cs` builds a deterministic batch and sends it through `RawAttendanceImportService`. It uses:

- `source_system = Simulation`
- `source_instance = local-simulation`
- `source_time_zone_id = Asia/Manila`
- Fixed date `2026-12-28`
- Transaction IDs `SIM-20261228-0001` at `07:55:00` with punch state `0` (Check In) and `SIM-20261228-0002` at `17:05:00` with punch state `1` (Check Out)
- Source record IDs `1` and `2`, terminal `SIM-TERMINAL-01` / `Simulation Terminal` / `Simulation Office`, verification type `1`, work code `0`, upload time equal to punch time

`OrganizationSeeder.EnsureDevelopmentSampleBiometricAsync()` locates the default company (`Company.DefaultId`) and default employee `ADMIN-001`. It assigns the sample Biometrics ID `000123` only when that employee has no Biometrics ID, no other employee in the company currently uses it, and no assignment history owns it for another employee. It never overwrites an existing Biometrics ID on `ADMIN-001`; if one already exists, that existing ID is returned for simulation. The default company is `DEFAULT`.

The setup console runs this development step only after a full setup (not `--reference-only`) and only when `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT` is exactly `Development`. Unset or any other value is treated as `Production`, so production setup never creates sample biometric IDs or simulated raw attendance. The import is idempotent: rerunning setup skips the two existing simulated transactions by source identity. Setup applies migrations first, so the Timekeeping schema must exist.

## Read API and access rules

Endpoints are under `/api/timekeeping/attendance` and require `timekeeping.attendance.read` plus the existing company and employee read-scope conventions.

| Endpoint | Query parameters | Response |
| --- | --- | --- |
| `GET /api/timekeeping/attendance` | `employeeId`, `fromDate`, `toDate`, `page` (default 1), `pageSize` (default 50, max 100) | `{ items, total, page, pageSize }` |
| `GET /api/timekeeping/attendance/options` | none | `{ employees: [{ id, employeeNumber, name, biometricsId }], timeZoneId }` |

Behavior:

- Exactly one company must be selected with `X-Company-Id`. Missing, multiple or unauthorized company selection is rejected with `400` (`ArgumentException`) or `401`/`403` through the normal authentication and permission pipeline. `timekeeping.attendance.read` must be granted globally or in that selected company.
- `fromDate` and `toDate` are inclusive calendar dates applied to the original local `punch_time`, not UTC. `fromDate > toDate` is rejected. Results are ordered newest first by `punch_time`, then `punch_time_utc`, then source identity.
- Rows include company, source identity, raw source record ID, matched employee ID/number/name (null when unresolved), `biometricId` (the raw `emp_code`), `punchTime`, `punchTimeUtc`, `sourceTimeZoneId`, `punchState`, terminal/area and verification/work fields, `uploadTime`, `importedAtUtc` and `isSimulated` (`true` when `sourceSystem` equals `Simulation`, case-insensitive).
- Global readers (including company-wide scope) see all raw rows for the selected company, including unmatched punches. Non-global scopes (own, team, department) resolve visible employee IDs through the Organization read-scope adapter and see only rows whose `employee_id` is in that visible set; unmatched rows have no employee and therefore remain hidden from scoped readers. Requesting an out-of-scope `employeeId` returns an empty page.
- The options endpoint lists only employees visible under the same read scope with their Biometrics ID and returns the selected company's time zone.
- Organization employee IDs and names are enriched by `RawAttendanceService` through `ITimekeepingOrganizationDirectory` from Organization data, not by joining another module's `DbContext`.
- Timekeeping uses its own `AuditLogs` table for write auditing; raw transactions are append-only.

## Frontend

The portal route is `/timekeeping/attendance` (**Workspace → Workshift & Schedules → Raw Attendance Logs**), declared in `ui_hris/src/features/timekeeping/module.ts` with permission `timekeeping.attendance.read` and a `Fingerprint` icon. The seeded Navigation item is `timekeeping.attendance` with sort order 70 under the Workshift & Schedules group.

The page is read-only and shows:

- Employee name/number or **Unmatched punch**, Biometric ID, punch timestamp in the original local time with source time zone, punch state label, device/terminal and area, source system and a **Simulated** badge for simulated rows.
- A page notice explaining that simulated rows are development demonstration data when any simulated row is present.
- Server-side filters for employee, inclusive from/to dates, clear filters, rows per page and pagination.
- A notice instead of data unless exactly one company is selected, matching the backend requirement.

Employee create/edit forms include an optional **Biometrics ID** field with trim and 50-character validation; the employee directory, details dialog, profile overview and employment tab display the value, preserving leading zeros.

## Migrations, verification and non-goals

Additive migrations:

- Organization: `20261228053605_AddEmployeeBiometricIds` (`AddEmployeeBiometricIds`) adds the nullable `BiometricsId` column, filtered company uniqueness index and append-only `EmployeeBiometricIdAssignments` table/indexes.
- Timekeeping: `20261228053612_InitialTimekeeping` (`InitialTimekeeping`) creates the `Timekeeping` schema, audit log table and immutable raw `time_in_out` table with its constraints and indexes.

Apply them with the setup console or `dotnet ef database update` after review using [Migration and database setup](FRESH_MIGRATION_AND_DATABASE_SETUP.md). Do not regenerate or rewrite applied migrations.

Focused coverage lives in `tests/HrisSys.IntegrationTests/BiometricAttendanceTests.cs` (uniqueness, leading zeros, reuse prevention, history, matching, duplicate transactions, historical mapping, seeding, timezone normalization, idempotency and company isolation), `tests/HrisSys.ApiTests/TimekeepingAttendanceApiTests.cs` (HTTP access, own/team/department/global scopes, filters, pagination, simulated labels, options and company isolation), and `ui_hris/src/features/timekeeping/raw-attendance-logs.test.tsx` plus employee tests for Biometrics ID display/search.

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
