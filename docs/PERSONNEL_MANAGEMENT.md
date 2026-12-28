# Personnel management

Personnel Management owns company-scoped employment contracts, employee movements and the resulting employment history. It is delivered in sequential phases. This document describes **Phase 1: module foundation and reference data**; employment contracts and employee movement transactions are intentionally out of scope for Phase 1.

The module follows the existing four-project structure under `src/Modules/PersonnelManagement` (`Domain`, `Application`, `Infrastructure`, `Presentation`) and owns its own EF Core context and SQL schema, `PersonnelManagement`. The API composition root registers the module in [Program.cs](../src/HrisSys.Api/Program.cs), and the host supplies authorization through [PersonnelAccess.cs](../src/HrisSys.Api/Integrations/PersonnelAccess.cs). The existing `PersonnelActions` scaffold is unchanged.

## Phase 1 scope

- Company-scoped **Contract Types** and **Employee Movement Types** reference data with CRUD, activation/deactivation, validation, row-version concurrency and audit logging.
- Idempotent default reference seeding for every existing Organization company during database setup.
- Permissions `personnel.contract-types.read/manage` and `personnel.movement-types.read/manage`, registered through Identity seeding and granted to the System Administrator role.
- Database-driven navigation group **Personnel Management** with **Contract Types** and **Movement Types** items, and frontend routes `/personnel/contract-types` and `/personnel/movement-types`.
- API integration tests and frontend component/route tests.

No employment contract records or employee movement transactions are created in Phase 1. The reference types are structured so later phases can reference them by ID from the same module.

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

## Schema

The additive migration `20261228073138_InitialPersonnelManagement` creates the `PersonnelManagement` schema with:

- `ContractTypes`
- `EmployeeMovementTypes`
- `AuditLogs`

Both reference tables have a primary key on `Id`, a `CompanyId` foreign key to `Organization.Companies` (`NO ACTION`), a check constraint requiring non-empty `Code` and `Name`, a unique index on `(CompanyId, NormalizedCode)` and a supporting index on `(CompanyId, IsActive)`. There are no destructive changes to existing schemas.

## Permissions

| Permission | Scope | Allows |
| --- | --- | --- |
| `personnel.contract-types.read` | Selected company | List and get contract types |
| `personnel.contract-types.manage` | Selected company | Create and update contract types and change active status |
| `personnel.movement-types.read` | Selected company | List and get employee movement types |
| `personnel.movement-types.manage` | Selected company | Create and update employee movement types and change active status |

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

## Setup and seeding

DatabaseSetup applies the Personnel Management migrations and calls `PersonnelReferenceSeeder` with all company IDs found in Organization (after the Organization seeder has run). This covers full setup and `--reference-only` upgrades.

```cmd
cd /d C:\Development\HrisSys
dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only
```

New companies created after setup can be seeded by rerunning setup; the seeder adds missing defaults without duplicating existing codes.

## Navigation and frontend

Navigation seeds a `Workspace` group **Personnel Management** (sort order 25) with:

- **Contract Types** (`/personnel/contract-types`, permission `personnel.contract-types.read`)
- **Movement Types** (`/personnel/movement-types`, permission `personnel.movement-types.read`)

Both paths are registered in `NavigationRouteCatalog.Routes`. The frontend feature lives at `ui_hris/src/features/personnel-management` and is registered in `ui_hris/src/app/config/modules.ts`.

- Both pages use the shared directory surface with client-side search, row details, create/edit dialogs and activate/deactivate actions.
- Creating and editing require the matching `.manage` permission; read-only users see list and details without write controls.
- Writes use the explicit write company and send its ID as `X-Company-Id`. The pages prompt for a company selection when none is active and remount when the company selection changes.
- Forms validate required code/name, length limits and code characters client-side, trim values, send `null` for blank descriptions and pass `rowVersion` on edits and status changes.

## Verification

- Backend build: `dotnet build HrisSys.slnx -c Release --no-restore`
- API tests: `dotnet test tests\HrisSys.ApiTests -c Release --no-build --filter "FullyQualifiedName~PersonnelReferenceApiTests|FullyQualifiedName~NavigationApiTests"` cover default seeding, validation, case-insensitive uniqueness, stale row versions, company isolation, audit rows, idempotent re-seeding, permission scopes and single-company enforcement.
- Navigation persistence/SQL assertions were updated for 35 default menu items and the new group.
- Model check: `dotnet ef migrations has-pending-model-changes --context PersonnelManagementDbContext -p src\Modules\PersonnelManagement\PersonnelManagement.Infrastructure -s src\HrisSys.Api` reports no pending changes.
- Frontend: `npm run lint`, `npm run build` and `npx vitest run src/features/personnel-management/personnel-management.test.tsx` in `ui_hris` cover list/search, validation, trimmed create payloads, edit row versions, status toggles, movement-type endpoints, read-only permission behavior and company selection.

## Planned phases

Phase 2 adds Employment Contract Management; later phases add contract lifecycle and approvals, employee movement management, movement approvals and effective-date execution, and employment history with a Personnel Management overview.
