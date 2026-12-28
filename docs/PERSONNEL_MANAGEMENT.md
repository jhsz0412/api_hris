# Personnel management

Personnel Management owns company-scoped employment contracts, employee movements and the resulting employment history. It is delivered in sequential phases. This document describes **Phase 1: module foundation and reference data**, **Phase 2: employment contract management**, **Phase 3: contract lifecycle and approvals**, **Phase 4: employee movement management**, **Phase 5: movement approvals and effective-date execution**, and **Phase 6: personnel overview and employment history**; final integration verification is Phase 7.

The module follows the existing four-project structure under `src/Modules/PersonnelManagement` (`Domain`, `Application`, `Infrastructure`, `Presentation`) and owns its own EF Core context and SQL schema, `PersonnelManagement`. The API composition root registers the module in [Program.cs](../src/HrisSys.Api/Program.cs), and the host supplies authorization through [PersonnelAccess.cs](../src/HrisSys.Api/Integrations/PersonnelAccess.cs). The existing `PersonnelActions` scaffold is unchanged.

## Phase 1 scope

- Company-scoped **Contract Types** and **Employee Movement Types** reference data with CRUD, activation/deactivation, validation, row-version concurrency and audit logging.
- Idempotent default reference seeding for every existing Organization company during database setup.
- Permissions `personnel.contract-types.read/manage` and `personnel.movement-types.read/manage`, registered through Identity seeding and granted to the System Administrator role.
- Database-driven navigation group **Personnel Management** with **Contract Types** and **Movement Types** items, and frontend routes `/personnel/contract-types` and `/personnel/movement-types`.
- API integration tests and frontend component/route tests.

No employment contract records or employee movement transactions are created in Phase 1. The reference types are structured so later phases can reference them by ID from the same module.

## Phase 2 scope

- Company-scoped **Employment Contracts** with contractual assignment, signing/period/probation dates, terms, remarks, primary designation, previous-contract reference, immutable revision history and private attachments.
- Contract endpoints under `/api/personnel/contracts`: filtered list, options, get, create/update/cancel draft, history and private attachment operations with row-version concurrency.
- Permissions `personnel.contracts.read` and `personnel.contracts.manage`, registered through Identity seeding and granted to the System Administrator role.
- Navigation item **Employment Contracts** under Personnel Management and the frontend route `/personnel/contracts`, with list/search/filter, details, create/edit draft form and draft cancellation.
- Additive `AddEmploymentContracts` and `CompleteContractDrafts` migrations and API/frontend tests.

## Phase 3 scope

- Centralized Approvals integration (`EMPLOYMENT_CONTRACT` application type) for new contracts, renewals and amendments, with durable submission recovery (`ContractRecoveryWorker`) and idempotent outcome handling (`ContractApprovalReceipt`).
- Full contract lifecycle statuses: `Draft`, `PendingApproval`, `Approved`, `Signed`, `Active`, `Expired`, `Superseded`, `Terminated`, `Rejected`, `Cancelled` (legacy `Completed = 6` preserved for compatibility).
- Separation of approval, signature confirmation (`POST /api/personnel/contracts/{id}/confirm-signature` with signed attachment upload on `Approved` contracts, signed date and actor), and effective-date activation (`ContractRecoveryWorker` / `ProcessEffectiveDatesAsync` using company time zone).
- Renewal and amendment workflows linking `PreviousContractId` and superseding the previous active contract only when the replacement contract becomes effective.
- Authorized termination (`POST /api/personnel/contracts/{id}/terminate` with non-future date and reason), automatic expiration of past-end contracts without terminating employment, and upcoming expiration queries (`GET /api/personnel/contracts/expiring?withinDays=`).
- Contract-scoped approval progress endpoint (`GET /api/personnel/contracts/{id}/approval`) and separate `employmentStatusName` display.
- Additive `AddContractLifecycle` (PersonnelManagement) and `RegisterEmploymentContractApprovalType` (Approvals) migrations.

## Phase 4 scope

- Company-scoped and cross-company **Employee Movements** (`EmployeeMovement`, `EmployeeMovementChange`, `EmployeeMovementAttachment`) supporting all seeded movement types (`PROMOTION`, `DEMOTION`, `DEPARTMENT-TRANSFER`, `COMPANY-TRANSFER`, `REASSIGNMENT`, `POSITION-CHANGE`, `REGULARIZATION`, `SECONDMENT`, `CONCURRENT-ASSIGNMENT`).
- Draft creation, editing, cancellation, filtered listing, details, current-vs-proposed Organization attribute diffs, and private attachments (`/api/personnel/movements`).
- Movement-specific validation, effective-date conflict detection (allowing concurrent assignments), and explicit dual-company authorization for cross-company transfers (`personnel.movements.read` and `personnel.movements.manage` on both source and destination companies).
- Draft creation never mutates Organization master data; Organization changes are deferred to Phase 5 execution.
- Additive `AddEmployeeMovements` migration, navigation item `/personnel/movements`, and frontend Employee Movements page.

## Phase 5 scope

- Centralized Approvals integration (`EMPLOYEE_MOVEMENT` application type) for employee movements with durable submission recovery (`ContractRecoveryWorker`), idempotent outcome handling (`MovementApprovalReceipt`), and lifecycle states (`Draft`, `PendingApproval`, `Approved`, `Scheduled`, `Executing`, `Completed`, `ExecutionFailed`, `Rejected`, `Cancelled`).
- Effective-date execution (`ExecuteDueMovementsAsync` / `ExecuteMovementAsync`) using the company time zone: future-dated approved movements remain `Scheduled` until their effective date is reached.
- Revalidation of employee active state, expected previous values, target references, and conflicts before execution; failed executions transition to `ExecutionFailed` with `FailureReason` and support manual recovery (`POST /api/personnel/movements/{id}/retry-execution`).
- Organization updates applied strictly through `IPersonnelMovementExecutor` (`EmployeeService` and `ICompanyEmploymentService`), recording immutable `EmployeeAssignment` and `EmployeeEmploymentHistory` rows with `PersonnelActionId`.
- Cross-company transfers preserve `PersonId`, separate source employment, deactivate source `CompanyMembership` and invalidate stale access, establish destination employment without transferring balances/permissions/contracts/schedules, and flag `DestinationSetupRequired` / `DestinationSetupNotes` for HR review.
- Additive `RegisterEmployeeMovementApprovalType` (Approvals) and `AddMovementLifecycle` (PersonnelManagement) migrations.

## Phase 6 scope

- Read-only `/api/personnel/overview` metrics and activity lists for contracts, approvals and movement execution, with expiration-window, effective-date, department, contract-type and movement-type filters.
- Read-only `/api/personnel/history` timeline combining Organization assignment/status history, activated contract records and completed movements, filterable by employee, department, source and inclusive effective-date range.
- Company-scoped permissions `personnel.overview.read` and `personnel.history.read`. A single-company overview requires its permission; a group summary additionally requires group-read authorization and permission in each selected company. History is restricted to exactly one selected company.
- Frontend Personnel Overview and Employment History routes, filters, read-only data tables and empty/error/loading states; no Organization, contract or movement records are changed by either endpoint.

## Phase 7 scope

- Full backend unit, integration, API and architecture test suite across Personnel Management, Navigation, Approvals and company boundaries.
- Full frontend suite, lint and production build; reconcile seeded application type and navigation expectations across modules.
- Confirm Personnel Management EF model has no unapplied model changes. No live database migration is applied by verification.

## Default reference data

Defaults are seeded per company only when the normalized code does not already exist for that company. Existing rows (including customized names, descriptions or inactive status) are preserved. Seeding is idempotent and runs for all Organization companies in both full setup and `--reference-only` setup modes.

### Contract Types

| Code | Name | Description |
| --- | --- | --- |
| `PERMANENT` | Permanent | Open-ended regular employment contract. |
| `FIXED-TERM` | Fixed-Term | Contract with a defined start and end date. |
| `PROBATIONARY` | Probationary | Probationary employment pending regularization. |
| `PROJECT-BASED` | Project-Based | Contract tied to a defined project or scope of work. |
| `SEASONAL` | Seasonal | Contract for a recurring seasonal period. |
| `CASUAL` | Casual | Casual employment with no fixed term. |

### Employee Movement Types

| Code | Name | Description |
| --- | --- | --- |
| `PROMOTION` | Promotion | Move to a higher-level role or classification. |
| `DEMOTION` | Demotion | Move to a lower-level role or classification. |
| `DEPARTMENT-TRANSFER` | Department Transfer | Transfer to another department within the same company. |
| `COMPANY-TRANSFER` | Company Transfer | Transfer from one company to another while preserving the shared person identity. |
| `REASSIGNMENT` | Reassignment | Change of assignment, supervisor or work location. |
| `POSITION-CHANGE` | Position Change | Change of position without a promotion or demotion. |
| `REGULARIZATION` | Regularization | Conversion to regular employment status after probation. |
| `SECONDMENT` | Secondment | Temporary assignment to another team, role or company. |
| `CONCURRENT-ASSIGNMENT` | Concurrent Assignment | Additional assignment held alongside the primary employment. |

Organization does not currently own equivalent contract-type or movement-type reference data (it owns employment types, employment statuses and document types), so Personnel Management owns these company-scoped entities.

## Entities and rules

Both `ContractType` and `EmployeeMovementType` derive from the shared abstract `PersonnelReferenceRecord`.

- **Company scope** - every row belongs to one Organization company (`CompanyId`). List/get/update/status operations are filtered by the caller's selected company; a record from another company returns `404`.
- **Code** - required, trimmed, maximum 30 characters, and case-insensitively unique within a company through a unique index on `(CompanyId, NormalizedCode)`. Codes may contain only letters, digits, hyphens, underscores or dots and must start with a letter or digit.
- **Name** - required, trimmed, maximum 100 characters.
- **Description** - optional, trimmed, maximum 500 characters; blank values are stored as `null`.
- **Active status** - new records default to active. Inactive types remain readable for historical use but are intended to be unavailable for new contracts or movements in later phases.
- **Concurrency** - updates and status changes require the current base64 `rowVersion`; stale or missing versions return `409` with a reload message. SQL Server `rowversion` columns enforce optimistic concurrency.
- **Audit** - `PersonnelManagementDbContext` inherits the shared audited context and writes append-only `AuditLogs` in the `PersonnelManagement` schema. Audit records store entity keys and changed field names only.
- **Serialized writes** - reference writes run in a serializable transaction holding a SQL Server application lock per company and resource (`Personnel.ReferenceData:{companyId}`). Under the in-memory test provider, equivalent writes are serialized in-process.

## Employment contracts

`EmploymentContract` is a company-scoped record referencing an Organization employee and a Personnel Management contract type.

- **Contract number** - required, trimmed, maximum 50 characters, and case-insensitively unique within a company through a unique index on `(CompanyId, NormalizedContractNumber)`. Duplicate numbers return `409`.
- **Employee** - required. Create and update require an existing, non-archived employee in the selected company; employees from another company, missing employees and archived employees are rejected with `400`. Employee names and numbers are resolved through the Organization adapter (`IPersonnelEmployeeDirectory`).
- **Contract type** - required. Create and update require an active contract type in the selected company; inactive, missing or other-company types are rejected with `400`. Existing contracts remain readable when their type is later deactivated.
- **Dates** - start date is required. End date, when present, must be on or after the start date. Probation start and end dates must be supplied together or omitted; probation start must be on or after the contract start, probation end on or after probation start, and probation end on or before the contract end when an end date exists.
- **Notes** - optional, trimmed, maximum 1000 characters; blank values are stored as `null`.
- **Status** - `EmploymentContractStatus` values are `Draft`, `PendingApproval`, `Approved`, `Active`, `Rejected`, `Completed`, `Terminated` and `Cancelled`, stored as integers and returned as strings by the API. New contracts start as `Draft`.
- **Draft-only edits** - only `Draft` contracts can be updated, cancelled or have attachments added/removed. Cancellation retains the contract, attachments and history; the legacy DELETE endpoint also cancels. Attempts to change a non-draft contract return `409`.
- **Concurrency** - updates, cancellation and attachment writes require the current base64 `rowVersion`. Missing `rowVersion` returns `400`; stale versions return `409` with a reload message. SQL Server `rowversion` columns enforce optimistic concurrency.
- **Audit and isolation** - contract writes append `AuditLogs` in the `PersonnelManagement` schema and run in a serializable transaction holding `Personnel.Contracts:{companyId}` (serialized in-process under the in-memory provider). All contract, history and attachment operations are company-scoped; records from another company return `404`.
- **Options** - the options endpoint returns active contract types, non-archived employees, active departments and active positions for the selected company.

### Contract revisions and attachments

- **Contractual fields**: optional `signedDate`, `departmentId`, `positionId`, `jobTitle` (200 characters), `terms` (10000), `remarks` (2000) and `previousContractId`. Blank text becomes null. Departments and positions must be active and belong to the selected company. These fields describe the contract and do not change the employee assignment.
- **Primary periods**: `isPrimary` defaults to true for new requests. Inclusive periods must not overlap another primary contract for the same company employment (Organization Employee ID), excluding cancelled/rejected contracts. Null end means open-ended. Separate employments are independent, including employments of the same shared person. Previous-contract references do not bypass overlap validation.
- **Previous contract**: must belong to the same company employment and start earlier. Changing a predecessor must preserve its successors' employment and date ordering.
- **Immutable history**: every creation, edit, cancellation and attachment change appends an `EmploymentContractVersion` in the same transaction. `version` is a server-generated revision number, distinct from optimistic `rowVersion`. Snapshot JSON has shape `{contract:{...},attachmentIds:[...]}`. EF persistence rejects manual snapshot insertion/update/deletion, contract deletion, company reassignment and modification of non-draft contracts, including synchronous saves. No approval/finalization API is exposed in this phase.
- **Private attachments**: `EmploymentContractAttachment` stores metadata and a generated private storage key. API DTOs and history never reveal the key. The API adapter reuses the existing document storage, filename/content validation, configured size limit and malware scanner (PDF/JPEG/PNG/DOCX only). Default limit is 10 MB; scanner limitations are the same as Employee Documents. Downloads require read permission and selected-company access, force attachment disposition and disable caching/content sniffing. Upload/removal requires manage permission, a draft and current contract row version. Refresh the contract after attachment writes.
- **Retention**: removal tombstones attachment metadata and excludes the file from all current attachment lists/downloads. Bytes stay in private storage for historical retention; there is no historical-download or purge endpoint in Phase 2. Staged files from failed writes are deleted on a best-effort basis. No public file URL is created.
- **Filtering**: GET list accepts optional `employeeId`, `status`, `expiresFrom`, `expiresTo`. Expiration bounds are inclusive and exclude open-ended contracts. Invalid status or inverted bounds return 400.

## Schema

The additive migration `20261228073138_InitialPersonnelManagement` creates the `PersonnelManagement` schema with:

- `ContractTypes`
- `EmployeeMovementTypes`
- `AuditLogs`

Both reference tables have a primary key on `Id`, a `CompanyId` foreign key to `Organization.Companies` (`NO ACTION`), a check constraint requiring non-empty `Code` and `Name`, a unique index on `(CompanyId, NormalizedCode)` and a supporting index on `(CompanyId, IsActive)`. There are no destructive changes to existing schemas.

The additive migration `20261228075241_AddEmploymentContracts` adds the `EmploymentContracts` table and an alternate unique key `AK_ContractTypes_CompanyId_Id` on `(CompanyId, Id)` on `ContractTypes` to support the composite foreign key. `EmploymentContracts` has:

- columns for `ContractNumber`, `NormalizedContractNumber`, `EmployeeId`, `ContractTypeId`, `StartDate`, `EndDate`, `ProbationStartDate`, `ProbationEndDate`, `Notes`, `Status`, audit fields and SQL `rowversion`;
- check constraints for a non-empty contract number and valid date/probation combinations;
- a foreign key to `Organization.Companies`, a composite foreign key `(CompanyId, ContractTypeId)` to `ContractTypes(CompanyId, Id)` and a composite foreign key `(CompanyId, EmployeeId)` to `Organization.Employees(CompanyId, Id)`;
- a unique index on `(CompanyId, NormalizedContractNumber)` and supporting indexes on `(CompanyId, EmployeeId)`, `(CompanyId, ContractTypeId)` and `(CompanyId, Status)`.

The additive migration `20261228084232_CompleteContractDrafts` adds the richer fields, composite department/position/predecessor foreign keys, primary-period lookup index, `EmploymentContractVersions` (unique company/contract/version) and `EmploymentContractAttachments` (unique company/storage key). Both child tables reference the parent by company. Existing contracts receive version 1 and a baseline JSON snapshot; they remain non-primary because the earlier schema had no primary designation. This avoids inventing a primary contract or failing upgrades on historical overlapping drafts. No existing employment assignment is modified. Migration scripts can be generated without connecting to or updating a live database.

## Permissions

| Permission | Scope | Allows |
| --- | --- | --- |
| `personnel.contract-types.read` | Selected company | List and get contract types |
| `personnel.contract-types.manage` | Selected company | Create and update contract types and change active status |
| `personnel.movement-types.read` | Selected company | List and get employee movement types |
| `personnel.movement-types.manage` | Selected company | Create and update employee movement types and change active status |
| `personnel.contracts.read` | Selected company | Read contracts, options, revision history and private attachments |
| `personnel.contracts.manage` | Selected company | Create, update and cancel drafts; upload/remove draft attachments |
| `personnel.movements.read` | Selected company (and target company for cross-company) | Read employee movements, options, and private attachments |
| `personnel.movements.manage` | Selected company (and target company for cross-company) | Create, update, and cancel draft movements; upload/remove draft attachments |
| `personnel.overview.read` | Selected company; group summary also requires group-read access | Read overview metrics and activity for selected companies |
| `personnel.history.read` | One selected company | Read chronological employment history |

Permissions are registered by Identity seeding (`Personnel Management` module group) and synchronized to the System Administrator role like other registered system permissions. Every Personnel Management request requires exactly one selected company (`X-Company-Id`/single selected company); combined multi-company reads return `400`. Reads require the read permission in the selected company. Writes require the manage permission plus authority to write in the selected company.

## API

All paths are under `/api/personnel`. Responses include the record ID, company-scoped fields and base64 `rowVersion`. Writes require one explicit `X-Company-Id`.

### Contract types

| Method | Path | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/api/personnel/contract-types` | `personnel.contract-types.read` | List contract types for the selected company |
| GET | `/api/personnel/contract-types/{id}` | `personnel.contract-types.read` | Get one contract type |
| POST | `/api/personnel/contract-types` | `personnel.contract-types.manage` | Create a contract type |
| PUT | `/api/personnel/contract-types/{id}` | `personnel.contract-types.manage` | Update a contract type |
| PUT | `/api/personnel/contract-types/{id}/status` | `personnel.contract-types.manage` | Activate/deactivate a contract type |

### Employee movement types

| Method | Path | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/api/personnel/movement-types` | `personnel.movement-types.read` | List movement types for the selected company |
| GET | `/api/personnel/movement-types/{id}` | `personnel.movement-types.read` | Get one movement type |
| POST | `/api/personnel/movement-types` | `personnel.movement-types.manage` | Create a movement type |
| PUT | `/api/personnel/movement-types/{id}` | `personnel.movement-types.manage` | Update a movement type |
| PUT | `/api/personnel/movement-types/{id}/status` | `personnel.movement-types.manage` | Activate/deactivate a movement type |

Create/update body: `{ code, name, description, isActive, rowVersion? }` (`rowVersion` is required for update). Status body: `{ isActive, rowVersion }`.

### Employment contracts

| Method | Path | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/api/personnel/contracts` | `personnel.contracts.read` | List employment contracts for the selected company |
| GET | `/api/personnel/contracts/options` | `personnel.contracts.read` | List active contract types and non-archived company employees |
| GET | `/api/personnel/contracts/{id}` | `personnel.contracts.read` | Get one employment contract |
| GET | `/api/personnel/contracts/{id}/approval` | `personnel.contracts.read` | Contract-scoped approval progress (`ApprovalConsumerStatus?`) |
| GET | `/api/personnel/contracts/expiring?withinDays=30` | `personnel.contracts.read` | List active contracts expiring within the given day window (0–3650) |
| POST | `/api/personnel/contracts` | `personnel.contracts.manage` | Create a draft employment contract |
| PUT | `/api/personnel/contracts/{id}` | `personnel.contracts.manage` | Update a draft employment contract |
| POST | `/api/personnel/contracts/{id}/submit` | `personnel.contracts.manage` | Submit a draft contract for centralized approval |
| POST | `/api/personnel/contracts/{id}/confirm-signature` | `personnel.contracts.manage` | Confirm signed document and date on an approved contract |
| POST | `/api/personnel/contracts/{id}/terminate` | `personnel.contracts.manage` | Terminate a signed or active contract (`terminationDate`, `reason`) |
| POST | `/api/personnel/contracts/{id}/cancel` | `personnel.contracts.manage` | Cancel a draft, body `{rowVersion}`, returns 204 |
| DELETE | `/api/personnel/contracts/{id}?rowVersion={base64}` | `personnel.contracts.manage` | Compatibility alias for cancellation, returns 204 |
| GET | `/api/personnel/contracts/{id}/versions` | `personnel.contracts.read` | Immutable revisions, newest first |
| GET | `/api/personnel/contracts/{id}/attachments` | `personnel.contracts.read` | Current attachment metadata |
| POST | `/api/personnel/contracts/{id}/attachments` | `personnel.contracts.manage` | Multipart `file`, `rowVersion`; returns attachment metadata |
| GET | `/api/personnel/contracts/{id}/attachments/{attachmentId}/download` | `personnel.contracts.read` | Authorized private download |
| DELETE | `/api/personnel/contracts/{id}/attachments/{attachmentId}?rowVersion={base64}` | `personnel.contracts.manage` | Remove attachment, returns 204 |

Create/update body: `{ contractNumber, employeeId, contractTypeId, startDate, endDate?, probationStartDate?, probationEndDate?, notes?, signedDate?, departmentId?, positionId?, jobTitle?, terms?, remarks?, previousContractId?, isPrimary, rowVersion? }` (`rowVersion` is required for update). Responses add resolved employee name/number, contract type name/code, status string, audit timestamps, integer `version` and base64 `rowVersion`. History DTO: `{id,version,snapshotJson,recordedAtUtc}`. Attachment DTO: `{id,fileName,contentType,fileSize,uploadedAtUtc}`. Options adds `departments` and `positions`, each shaped `{id,name}`.

### Personnel overview and employment history

| Method | Path | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/api/personnel/overview` | `personnel.overview.read` | Return contract/movement metrics, upcoming expirations, pending approvals, execution failures and recent activity |
| GET | `/api/personnel/history` | `personnel.history.read` | Return a read-only timeline of Organization, contract and completed movement events |

Overview accepts `withinDays` (1–365, default 30), `departmentId`, `contractTypeId`, `movementTypeId`, inclusive `from`/`to`, and `includeGroupCompanies`. Group mode only covers companies in the authorized selected-company context and requires group-read access plus `personnel.overview.read` on each included company. History accepts `employeeId`, `departmentId`, `source` (`Organization`, `Contract`, or `Movement`), and inclusive `from`/`to`; it requires exactly one selected company. Inverted date ranges are rejected. Event occurrence timestamps are UTC; effective dates are business dates.

## Setup and seeding

DatabaseSetup applies the Personnel Management migrations and calls `PersonnelReferenceSeeder` with all company IDs found in Organization (after the Organization seeder has run). This covers full setup and `--reference-only` upgrades.

```cmd
cd /d C:\Development\HrisSys
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only
```

New companies created after setup can be seeded by rerunning setup; the seeder adds missing defaults without duplicating existing codes.

## Navigation and frontend

Navigation seeds a `Workspace` group **Personnel Management** (sort order 25) with:

- **Personnel Overview** (`/personnel/overview`, permission `personnel.overview.read`)
- **Employment Contracts** (`/personnel/contracts`, permission `personnel.contracts.read`, icon `FileSignature`, sort order 5)
- **Employee Movements** (`/personnel/movements`, permission `personnel.movements.read`)
- **Employment History** (`/personnel/history`, permission `personnel.history.read`)
- **Contract Types** (`/personnel/contract-types`, permission `personnel.contract-types.read`)
- **Movement Types** (`/personnel/movement-types`, permission `personnel.movement-types.read`)

All paths are registered in `NavigationRouteCatalog.Routes`. The frontend feature lives at `ui_hris/src/features/personnel-management` and is registered in `ui_hris/src/app/config/modules.ts`.

- The reference pages use the shared directory surface with client-side search, row details, create/edit dialogs and activate/deactivate actions.
- The Employment Contracts page provides client-side search and contract-type filtering, a details dialog, a create/edit draft form dialog with employee and active contract-type options, and draft cancellation confirmation. Only drafts show write controls.
- Personnel Overview displays company-scoped summary metrics, upcoming contract expirations, pending approvals, execution failures and recent activity. Employment History displays a read-only, searchable timeline with source and effective-date filters. The history page requires one selected company; the overview only allows combined selected companies for users with group-read access.
- Creating and editing require the matching `.manage` permission; read-only users see list and details without write controls.
- Writes use the explicit write company and send its ID as `X-Company-Id`. The pages prompt for a company selection when none is active and remount when the company selection changes.
- Forms validate required code/name, length limits, code characters, contract dates and probation rules client-side, trim values, send `null` for blank optional values and pass `rowVersion` on edits, status changes and cancellations.

## Verification

- Backend build: `dotnet build HrisSys.slnx -c Release --no-restore`
- API tests: `dotnet test tests\HrisSys.ApiTests -c Release --no-build --filter "FullyQualifiedName~PersonnelReferenceApiTests|FullyQualifiedName~EmploymentContractApiTests|FullyQualifiedName~PersonnelOverviewApiTests|FullyQualifiedName~NavigationApiTests"` cover default seeding, validation, concurrency, company isolation, contract lifecycle, overview/history filtering and authorization, and navigation.
- Full backend verification: `dotnet test HrisSys.slnx -c Release --no-restore` (196 tests passed across unit, integration, API and architecture projects). Navigation persistence/SQL assertions cover 39 default menu items, and Approval tests cover all six registered application types including the contract and movement consumers.
- Model check: `dotnet ef migrations has-pending-model-changes --context PersonnelManagementDbContext -p src\Modules\PersonnelManagement\PersonnelManagement.Infrastructure -s src\HrisSys.Api` reports no pending changes.
- Frontend: `npm run lint` and `npm run build` pass. The full Vitest suite passes 150 tests across 27 files using `npm test -- --maxWorkers=1 --no-file-parallelism` in `ui_hris`; limiting workers avoids unrelated jsdom worker timeouts on constrained environments.

Phase 7 verification is complete. No migrations were applied to a live database.
