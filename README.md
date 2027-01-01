# HrisSys backend

HrisSys is a human resource information system built with ASP.NET Core 10, EF Core 10 and SQL Server. A single Web API hosts the business modules. **Identity** manages accounts and permissions. **Organization** manages employees, departments and positions. **Navigation** stores database-driven menu sections, items, permissions, previews and audit history. **Approvals** manages company approval workflows and previews routing for an employee. See [Approvals Phase 2](docs/APPROVALS_PHASE_2.md). **Leave** manages company leave policies, working calendars, manual balance ledgers and applications routed through Approvals. **Scheduling** manages shifts, patterns and schedule changes. **Timekeeping** stores biometric attendance transactions. **Personnel Management** owns contracts and movements. **Employee Relations** provides confidential incidents, cases, notices, investigations, decisions and disciplinary-action execution tracking, including NTE and Notice-of-Decision approval integration. See [Employee Relations](docs/EMPLOYEE_RELATIONS.md).

Employee 201 and Employee Files are part of Organization. The existing profile workspace reads Organization records and authorized source projections from Personnel Management and Employee Relations without copying their records or files. Its Overview summarizes missing/actionable, pending-verification, expiring and expired document requirements from the authorized completeness projection. Employee document types configure categories, upload policies, employment-scoped requirements and company-local expiration reminders; metadata, checksums, version history, verification, renewal and reasoned exemptions support compliance review without duplicate uploads. See [Employee 201 and Employee Files](docs/EMPLOYEE_201_FILES.md) for ownership boundaries and remaining gaps.

See [Recruitment Management](docs/RECRUITMENT_MANAGEMENT.md) for the ATS implementation status and its integration boundaries.

DatabaseSetup initializes the Recruitment schema and adds missing company reference values, the standard pipeline and three starter interview scorecard templates (HR Screening, Technical Interview, Panel Interview). It also registers the Recruitment Settings menu and grants the system administrator the registered settings permissions.

Manpower requests use the company’s active department and position assignments, employment types, and authorized headcount. Configure and activate a **Manpower Request** workflow in centralized Approvals before enabling submissions for employees.

Approved manpower requests are the requisitions for Recruitment vacancies. A requisition can allocate its approved slots across vacancies, and each vacancy can have several internal or external posting channels.

Recruitment candidates and vacancy applications are separate records. Candidate profiles support company-scoped duplicate review, consent, talent categories, confidential notes and private document access.

Careers requires a company privacy notice, and anonymous listings require explicit company opt-in. External applications also require the configured SMTP delivery service. See the Recruitment guide for the configuration keys and authorization rules.

[First-time setup](#first-time-setup) · [Configuration](#configuration) · [Verification](#verification) · [Deployment](#deployment) · [Architecture](#architecture) · [API reference](#api-reference) · [Troubleshooting](#troubleshooting)

## Run an initialized checkout

From Windows CMD, start the API and leave the window open.

```cmd
cd /d C:\Development\HrisSys
dotnet run --project src\HrisSys.Api --launch-profile http
```

| Local service | Address                       | Expected result                               |
| ------------- | ----------------------------- | --------------------------------------------- |
| API           | http://localhost:5068         | Base URL for clients                          |
| Health        | http://localhost:5068/health  | HTTP 200 when the process is serving requests |
| Swagger       | http://localhost:5068/swagger | Interactive API documentation in Development  |
| Staff portal  | http://localhost:5174         | Separate React application                    |

The frontend has its own Git repository. Place it under `ui_hris` for the paths below. Cloning the backend alone leaves that folder absent. Use a second CMD window to run the frontend. Run `npm ci` on first checkout or after a lockfile update.

```cmd
cd /d C:\Development\HrisSys\ui_hris
npm ci
npm run dev
```

Sign in as `administrator` with the password chosen during setup. Check the dashboard, open **Departments**, and confirm the database-driven sidebar and breadcrumbs match the seeded Navigation data. Open **Menu Items** under **Workspace › Navigation** to inspect the sections and menu items. This exercises the API, SQL connection and authorization. The health endpoint checks process availability only.

## First-time setup

Use the .NET 10 SDK selected by [global.json](global.json), SQL Server 2022 Developer Edition or a compatible SQL Server instance, and Windows CMD. Node.js 24 is used for the local key-generation example and the separate frontend. The default connection uses the current Windows account on `localhost`. Setup needs rights to create or migrate the target database.

### 1. Restore and build

```cmd
cd /d C:\Development\HrisSys
dotnet --version
dotnet restore HrisSys.slnx
dotnet build HrisSys.slnx --no-restore
```

### 2. Configure a local signing key

Skip this step if the API already has a signing key. The following command generates 48 random bytes and pipes the encoded value directly to the API's .NET user secrets. Replacing a key invalidates existing JWTs. User secrets are local development storage and are unencrypted.

```cmd
node -e "process.stdout.write(JSON.stringify({Jwt:{SecretKey:require('node:crypto').randomBytes(48).toString('base64')}}))" | dotnet user-secrets set --project src\HrisSys.Api
```

### 3. Initialize the database

**Confirm the target server and database before running setup.** Defaults point to `localhost` and `HrisSysDb`. If needed, set the connection override in [Configuration](#configuration) first. API startup never applies migrations.

```cmd
cd /d C:\Development\HrisSys
set "HRIS_ADMIN_PASSWORD=<your-unique-password>"
SetupAdministrator.cmd
set "HRIS_ADMIN_PASSWORD="
```

Use a unique password of 12 to 128 characters. The [CMD wrapper](SetupAdministrator.cmd) runs the setup console in its own `setlocal` scope, so clear `HRIS_ADMIN_PASSWORD` in your CMD window after it exits.

The [setup console](src/HrisSys.DatabaseSetup/Program.cs) applies Organization, Identity, Navigation, Approvals, Leave, Scheduling, Timekeeping and Personnel Management migrations in that order. The Approvals migration seeds the application type registry. Setup seeds Organization reference data and the minimal default company `DEFAULT` (Default Company), department `ADMIN` (Administration), position `MANAGER` (Manager), and employee `ADMIN-001` (System Administrator) with initial assignment and status history. It grants the System Administrator role all registered permissions, including `identity.group.read`, `identity.group.write`, `timekeeping.attendance.read` and the `personnel.*` permissions, and assigns it to `ADMINISTRATOR` in the default company. The default company membership and `ADMINISTRATOR` account link to employee `ADMIN-001`. A full setup run also seeds the client organization chart in companies `MAIN`, `COMPANY1` and `COMPANY2`: 41 employees with departments, positions and reporting lines, plus one login per employee with default password `Hris@123!!Hris`. See [default data seeding](docs/DEFAULT_DATA_SEEDING.md). Setup seeds six default contract types and nine default employee movement types for every existing company. Setup seeds the Navigation `Workspace` and `Administration` sections and their 94 default menu items, grouped under Organization, Personnel Management (including **Employment Contracts**, **Contract Types** and **Movement Types**), Approval Management, Benefits Management (**Overview**, **Benefit Plans**, **Benefit Providers**, **Employee Benefits**, **Benefit Requests**) and Employee Self-Service (**My Benefits**), Leave Management, Workshift & Schedules, Timekeeping (including **Biometrics Data**) and Navigation in Workspace plus Administration under the Administration section, including the protected Dashboard, Administration group and Menu Items entries.

To opt into simulated biometric punches for December 1–16, 2026, run full DatabaseSetup in Development with `--seed-biometric-samples`. The sample excludes the system administrator and reuses Company, Scheduling, Leave, and biometric ID ownership rules. See [Biometric employee mapping and raw attendance](docs/BIOMETRIC_ATTENDANCE.md).

Rerunning setup applies pending migrations, synchronizes the System Administrator role with full access to every registered permission (including group oversight, timekeeping attendance, personnel management and custom permissions), restores the default administrator's membership, role and employee link, and restores missing seeded Navigation sections or items. It preserves existing passwords, permission metadata, custom permission state, menu customizations, existing employee Biometrics IDs, existing biometric ID ownership history, existing contract/movement type and employment contract records/customizations and additional organization records already present. An interrupted first run can leave the schema and grants ready before the account exists. Rerun setup to finish.

| Setup mode                                                                                                                     | Windows CMD command                                                                                         |
| ------------------------------------------------------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------- |
| Full setup, including first administrator creation (`HRIS_ADMIN_PASSWORD` required only when the administrator does not exist) | `dotnet run --project src\HrisSys.DatabaseSetup` or `SetupAdministrator.cmd` with `HRIS_ADMIN_PASSWORD` set |
| Migrations, reference data, Identity permission registry and Navigation menu sync, skipping administrator creation             | `dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only`                                        |

`--reference-only` is intended for an existing database whose administrator already exists. It prints `Identity registry and administrator role synchronized.` followed by `Navigation menus synchronized.`. The optional `--grant-group-administrator` flag is retained for compatibility with existing scripts; normal setup already grants the System Administrator role full group oversight, so the flag is no longer required.

Continue with [Run an initialized checkout](#run-an-initialized-checkout).

For additive upgrades and fresh database initialization, follow [Migration and database setup](docs/FRESH_MIGRATION_AND_DATABASE_SETUP.md). Do not drop an existing database or regenerate applied migrations for this upgrade.

## Configuration

[appsettings.json](src/HrisSys.Api/appsettings.json) contains shared development defaults. The API reads standard ASP.NET Core configuration, including user secrets in Development. DatabaseSetup reads its copied appsettings file and environment variables. Use the same database target in both processes. A CMD `set` applies only to that window and processes launched from it.

| Environment variable                | Default or requirement                                                                                               |
| ----------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| `ConnectionStrings__HrisSys`        | Local SQL Server with Windows authentication. Override for both setup and API.                                       |
| `Jwt__SecretKey`                    | Required via a secure source. At least 32 UTF-8 bytes. Use a randomly generated value per environment.               |
| `Jwt__Issuer`                       | `HrisSys.Api`                                                                                                        |
| `Jwt__Audience`                     | `ui_hris`                                                                                                            |
| `Jwt__AccessTokenMinutes`           | 15 by default, allowed range 1–60                                                                                    |
| `Cors__Origin`                      | `http://localhost:5174`. One exact frontend origin, without a trailing slash or path.                                |
| `DataProtection__EncryptionMode`    | Defaults to `Certificate`. Use `AesGcm` for restricted shared IIS, `CertificateFile` for a private PFX, or `WindowsDpapi` for a compatible single-server Windows deployment. |
| `DataProtection__KeyDirectory`      | Required outside Development and whenever using `AesGcm`, `CertificateFile`, or `WindowsDpapi`. Use an absolute, persistent, private path writable by the API identity. |
| `DataProtection__MasterKey`         | Required in `AesGcm` mode. Supply a dedicated, randomly generated 32-byte Base64 key through the host's secret configuration. |
| `DataProtection__MasterKeyId`       | Defaults to `default` in `AesGcm` mode. Use a new identifier on rotation and retain old keys under `DataProtection__PreviousMasterKeys__<id>`. |
| `DataProtection__CertificateThumbprint` | Required outside Development in `Certificate` mode. Install the certificate and private key in the API identity's `CurrentUser\My` store. |
| `DataProtection__CertificatePath` | Required in `CertificateFile` mode. Use an absolute path to a password-protected RSA PFX outside the web root and publish target. |
| `DataProtection__CertificatePassword` | Required in `CertificateFile` mode. Inject the PFX password through the hosting secret configuration. |
| `Documents__StoragePath`            | Optional private folder for employee documents and company logos. Empty uses `App_Data/employee-documents` under the API content root. |
| `Documents__MaxFileSizeBytes`       | Optional maximum upload size in bytes. Default `10485760` (10 MB).                                                   |
| `Documents__MaxVersionsPerDocument` | Optional maximum document versions. Default `50`.                                                                    |
| `HRIS_ADMIN_PASSWORD`               | Setup only, when creating the first administrator unattended. Remove it after initialization.                        |

Example for local development only. The backend does not automatically read a `.env` file.

```cmd
set "ConnectionStrings__HrisSys=Server=localhost;Database=HrisSysDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"
set "Jwt__AccessTokenMinutes=15"
set "Cors__Origin=http://localhost:5174"
```

## Verification

```cmd
cd /d C:\Development\HrisSys
dotnet build HrisSys.slnx -c Release
dotnet test HrisSys.slnx -c Release --no-build --filter Category!=SqlServer
```

Unit, architecture, in-memory API and persistence tests can run without SQL Server. SQL Server integration tests (`Category=SqlServer`) cover Identity, Organization, Navigation, Approvals, Leave, Scheduling and Timekeeping in disposable LocalDB databases under `(localdb)\MSSQLLocalDB`.

```cmd
dotnet test HrisSys.slnx -c Release --no-build
```

### EF Core model checks

Install the EF 10 CLI once if missing with `dotnet tool install --global dotnet-ef --version 10.0.16`. Configure the local signing key first. These checks compare each model with its migration snapshot without applying schema changes.

```cmd
dotnet ef migrations has-pending-model-changes -c OrganizationDbContext -p src\Modules\Organization\Organization.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c IdentityDbContext -p src\Modules\Identity\Identity.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c NavigationDbContext -p src\Modules\Navigation\Navigation.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c TimekeepingDbContext -p src\Modules\Timekeeping\Timekeeping.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c PersonnelManagementDbContext -p src\Modules\PersonnelManagement\PersonnelManagement.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c BenefitsDbContext -p src\Modules\Benefits\Benefits.Infrastructure -s src\HrisSys.Api
```

Expected: each command reports `No changes have been made to the model since the last migration.`

Employee 201/Employee Files phase verification, the current backend test-suite exceptions and reconciliation limits are recorded in [the module documentation](docs/EMPLOYEE_201_FILES.md).

Keep migrations and snapshots in the owning Infrastructure project's `Persistence/Migrations` folder. Review generated SQL, data transformations and the cross-schema employee foreign key before applying changes. Navigation owns the separate `Navigation` SQL schema and has no cross-context foreign keys. Timekeeping owns the separate `Timekeeping` SQL schema; its `time_in_out` table has a cross-schema company foreign key and a nullable composite employee reference to Organization. Personnel Management owns the separate `PersonnelManagement` SQL schema; its reference tables have cross-schema company foreign keys to Organization, and `EmploymentContracts` references `Organization.Employees` together with `ContractTypes` by company.

## Deployment

For Windows IIS shared hosting, including MonsterASP, follow the [IIS production deployment guide](docs/IIS_PRODUCTION_DEPLOYMENT.md).

1. Build and test the reviewed revision in a clean workspace. Publish the API and setup console separately. Framework-dependent deployments require the .NET 10 ASP.NET Core runtime.
2. Inspect the output for environment files and credentials. Inject production settings at runtime using the deployment platform's secret store. Use `ASPNETCORE_ENVIRONMENT=Production`, a trusted SQL Server certificate with `TrustServerCertificate=False`, a unique signing key shared by API instances and the exact HTTPS frontend origin.
3. Back up the database and verify the restore plan. Run the published setup console once per release with migration rights. Remove the bootstrap secret after first use. Run the API under a separate least-privilege identity.
4. Serve the API over HTTPS. If a reverse proxy terminates TLS, enforce HTTPS there and restrict direct backend access. Login throttling uses the connection IP. Verify proxy handling and per-instance limits before scaling.
5. Check health, authenticated access, denied access and logout. Confirm Swagger is disabled. Monitor HTTP errors, login failures, lockouts and database connectivity. Keep tokens, passwords and personal data out of logs.
6. Retain the preceding API release. Only roll back the application against a compatible schema. For incompatible changes use the reviewed database recovery plan.

Build the release artifacts from the backend root with Windows CMD.

```cmd
dotnet publish src\HrisSys.Api -c Release -o artifacts\api
dotnet publish src\HrisSys.DatabaseSetup -c Release -o artifacts\setup
```

Run `dotnet HrisSys.DatabaseSetup.dll` from the deployed setup directory after checking its target. Run `dotnet HrisSys.Api.dll` from the API directory under the service manager. Keep the setup console outside the web root.

## Architecture

Open `HrisSys.slnx` to browse the 22 modules under `src/Modules`. Organization, Identity, Navigation, Approvals, Leave, Scheduling, Timekeeping, Personnel Management and Benefits expose APIs. The remaining 13 modules are buildable project scaffolds.

```text
src/
  HrisSys.Api/
  HrisSys.DatabaseSetup/
  BuildingBlocks/
  Modules/
    Organization/
    Identity/
    Navigation/
    Recruitment/
    Timekeeping/
    Scheduling/
    Leave/
    Overtime/
    Payroll/
    Statutory/
    Benefits/
    Loans/
    Performance/
    PersonnelManagement/
    PersonnelActions/
    EmployeeRelations/
    Expenses/
    Offboarding/
    Approvals/
    Notifications/
    Reporting/
    Audit/
tests/
```

Each module owns four .NET 10 projects. Domain holds business rules. Application references Domain and defines use cases and contracts. Infrastructure references Application and Domain to implement persistence and integrations. Presentation references Application for HTTP endpoints. Keep cross-module adapters in the API host.

The API registers modules, controller assemblies and authentication. Organization, Identity, Navigation, Approvals, Leave, Scheduling, Timekeeping, Personnel Management and Benefits own independent EF contexts and SQL schemas in the same database. Benefits owns the `benefits` schema with cross-schema company and employee references to Organization; its additive migrations are applied by DatabaseSetup after Performance and before seeding. The employee adapter supplies employment eligibility and current department data to Identity. Navigation gets actor, permission and role data through an Identity adapter. Approvals, Leave, Scheduling and Timekeeping read company time zones and reference data through Organization application contracts. Timekeeping does not query Organization's `DbContext` directly; an Organization adapter resolves company time zones, employee visibility and biometric ID matches. [API composition](src/HrisSys.Api/Program.cs)

Navigation owns its sections, items, permission links and append-only audit log in the `Navigation` schema. It does not query another module's `DbContext`, and no other module queries `NavigationDbContext` for business rules. Internal menu routes are validated against `NavigationRouteCatalog.Routes`; new frontend pages must be added there before they can be assigned to a menu item.

## API reference

See [Approvals workflow management and route preview](docs/APPROVALS_PHASE_2.md) for Approvals endpoints, permission scopes and effective dates.

See [Approvals execution](docs/APPROVALS_PHASE_3.md) for the internal submission, decision, cancellation and request-state services.

See [Approvals consumer integration](docs/APPROVALS_INTEGRATION.md) for submission coordination, outcome delivery and consumer retries.

See [Approval Workflows and Approval Inbox](docs/APPROVALS_INBOX.md) for portal routes, assignment visibility, and decision permissions.

See the [Approvals verification and handoff](docs/APPROVALS_HANDOFF.md) for the test coverage, first consumer example and Windows CMD verification commands.

See [Leave management](docs/LEAVE_MANAGEMENT.md) for policies, calendars, manual entitlements, eligibility, attachments, approval integration, cancellation, permissions and deployment commands.

The Leave V2 inventory in the same guide records the existing ledger, Scheduling and Centralized Approvals contracts used by the enhancement.

Leave Types supports company-configured entitlement, credit method, employment type, job classification, tenure, permitted portions, filing limits, carryover and expiration.

Leave Balances previews and executes bulk allocations, scheduled accrual, carryover and expiration through the existing ledger.

Leave applications support hourly coverage on published shifts with duration and balance previews. Timed conflicts with pending or approved Leave and Overtime are checked before filing.

Leave Administration includes an overview and approved leave calendar filtered by company and department. My Leave includes applicable policies, balances, CTO, expiry and own credit history.

An internal company-scoped reader exposes approved Leave coverage and the recorded paid classification for future Timekeeping and Payroll use.

Attendance Applications builds on Timekeeping's raw attendance and expected-work readers. The Timekeeping inventory records the existing ownership of CTO, Change Schedule, Centralized Approvals and private employee evidence. [Timekeeping inventory](docs/BIOMETRIC_ATTENDANCE.md)

The company and self-service Attendance Applications routes share scoped drafts, version checks, approval tracking and Employee Files references.

My Attendance Applications exposes existing Overtime-funded CTO credits and links to Leave-owned CTO filing and reservations.

Change Schedule requests can amend multiple published future dates in one Scheduling-owned approval and preserve their original schedule revisions.

DTR applications reference published shifts and raw attendance. Approval stores the correction as a separate audited authorization.

Excuse Tardiness and Undertime requests record approved exceptions based on published work and any available explicit punch evidence.

Official Business uses its existing approval registration and stores authorized offsite work based on published working intervals.

Biometrics Data extends the existing read-only Timekeeping route and the immutable `Timekeeping.time_in_out` store. See the [biometric attendance documentation](docs/BIOMETRIC_ATTENDANCE.md) for the storage, mapping and setup contracts.
Disposable LocalDB verification generated 984 simulated punches for 41 eligible employees. A repeat run inserted zero duplicates.
Remote Work validates planned shifts, breaks, and requested minutes against published schedules, including overnight and flexible shifts.
Attendance Overview shows pending approval totals and a calendar of approved exceptions. Rest Day Work authorizes activity on published rest dates and directs compensation requests to Overtime.
Employee 201 shows scoped attendance history, and Offboarding scheduling clearance checks outstanding attendance applications. The Timekeeping authorization reader exposes active approved snapshots for future reconciliation.

See [Scheduling](docs/SCHEDULING.md) for typed and split company shifts with segments, flexible scheduling modes, grace and capture windows, shift overtime overrides, night differential windows, rotating patterns with line metadata and time-override snapshots, named bulk Range/Template assignments with conflict preview and idempotent replacement, publication, holiday ownership, Change Schedule approvals, Leave and Overtime integration, and database setup.

Schedule publication exposes dated shift details, revision history, and affected Leave and Overtime records for authorized reconciliation. Timekeeping Foundation and Payroll have read-only contracts for published expected work, attendance windows and night differential inputs.

The final Scheduling migration adds company work-location references to templates and explicit day offsets for overnight flexible schedules. Existing location labels and schedule revisions remain available after DatabaseSetup.

**Overtime Management** provides company-scoped policy revisions, staff and employee self-service filing, Centralized Approvals, actual verification, and authorized Payroll and CTO disposition. Its overview and source-owned Employee 201 and Offboarding views use effective employment, published Scheduling, Leave, Employee Files, and read-only Timekeeping contracts. DatabaseSetup applies the `overtime` schema and seeds one unpublished starter template per company. CTO starts disabled. See [Overtime Management](docs/OVERTIME_MANAGEMENT.md) for configuration and the phase ledger.

See [Biometric employee mapping and raw attendance](docs/BIOMETRIC_ATTENDANCE.md) for employee Biometrics IDs, immutable raw attendance storage, simulation seeding, access rules and future ZKBioTime integration points.

See [Personnel management](docs/PERSONNEL_MANAGEMENT.md) for Phase 1 company-scoped contract types and employee movement types and Phase 2 employment contract drafts, primary-period validation, private attachments, immutable revisions and cancellation, including endpoints, permissions, validation, seeding and setup.

### Identity and access

- Use Swagger to POST `/api/users/login` with `username` and `password`. Paste the returned access token into **Authorize**. Never share tokens. Login is limited to 20 attempts per IP per minute. Five consecutive incorrect passwords lock the account for 15 minutes and invalidate its sessions. This is separate from administrative deactivation. Accounts marked MustChangePassword have no permission grants until the password changes.
- GET `/api/users/me` returns the current profile. POST `/api/users/logout` revokes just that JWT. POST `/api/users/change-password` accepts `currentPassword` and `newPassword` and invalidates all sessions.
- The API checks token signature, expiration, issuer, audience, token ID, active status and user and role versions on every authenticated request. It derives role and permission claims from SQL. Dynamic policies require the corresponding permission. A 401 ends the local session. A 403 means the signed-in user lacks access.

| Endpoint                        | Permission                                       | Body                                                               |
| ------------------------------- | ------------------------------------------------ | ------------------------------------------------------------------ |
| GET /api/users                  | identity.users.read                              |                                                                    |
| POST /api/users                 | identity.users.manage                            | username, password, optional employeeId, email, mustChangePassword |
| PUT /api/users/{id}             | identity.users.manage                            | employeeId, email, mustChangePassword, rowVersion                  |
| PUT /api/users/{id}/status      | identity.users.manage                            | isActive, reason, rowVersion                                       |
| POST /api/users/{id}/unlock     | identity.users.manage                            | rowVersion                                                         |
| DELETE /api/users/{id}          | identity.users.manage                            |                                                                    |
| PUT /api/users/{id}/roles       | identity.users.manage and identity.grants.manage | assignments array of `{ roleId, scopes }`, rowVersion              |
| GET /api/roles                  | identity.roles.read                              |                                                                    |
| POST /api/roles                 | identity.roles.manage                            | name                                                               |
| PUT /api/roles/{id}             | identity.roles.manage and identity.grants.manage | name, description, isActive, rowVersion                            |
| PUT /api/roles/{id}/permissions | identity.roles.manage and identity.grants.manage | ids array of permission GUIDs                                      |
| DELETE /api/roles/{id}          | identity.roles.manage and identity.grants.manage |                                                                    |
| GET /api/permissions            | identity.permissions.read                        |                                                                    |
| POST /api/permissions           | identity.permissions.manage                      | code, name, module, description, isActive                          |
| PUT /api/permissions/{id}       | identity.permissions.manage                      | name, module, description, isActive, rowVersion                    |
| DELETE /api/permissions/{id}    | identity.permissions.manage                      |                                                                    |

Assignments replace the entire set for the selected company. An empty array clears all roles there. Each assignment needs a role from the selected company and at least one scope. Changing role assignments also requires `identity.grants.manage` and `identity.users.manage`. Role names are unique within a company, and the same user can hold different company-scoped roles when a member of multiple companies. Effective grants are limited to selected companies where the principal has active membership. Combined reads require the requested permission in every selected company; writes require one explicit company. `/api/users/me` currently returns the union of permissions across selected companies, so the portal can show a menu item or control that the backend rejects when the permission is missing in one selected company. Treat those UI affordances as hints; backend authorization remains authoritative. The System Administrator role receives all registered system permissions plus any custom registered permissions, including explicit `identity.group.read` and `identity.group.write` oversight, which expands known read/manage actions across active companies for full system administration. Other roles receive group oversight only when explicitly assigned. Changing role assignments or role permissions invalidates affected sessions so the new grants apply after the next sign-in. Treat `identity.roles.manage`, `identity.grants.manage`, `identity.permissions.manage`, `identity.users.manage` and group oversight as privileged because they can grant administrative access. The bootstrap account must stay active and retain its administrator role, which must keep all registered system permissions (including `companies.*`, `navigation.*` and `approvals.workflows.*` permissions). New permission codes take effect wherever a backend action requires the corresponding policy.

### Organization

Use Swagger for administrative operations. All paths below start with `/api/organization/` except company and membership endpoints, which start with `/api/`. Each read permission authorizes the full corresponding directory. Department ID is resolved from the current employee assignment and returned by `/api/users/me`. Business requests must include the selected company in `X-Company-Id`.

| Resource                                                                | Methods                                                                                                    | Permissions                                                                                                                    |
| ----------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------ |
| departments                                                             | GET, POST, PUT /{id}, PUT /{id}/status, DELETE /{id}                                                       | departments.read for reads, departments.manage for writes                                                                      |
| positions                                                               | GET, POST, PUT /{id}, PUT /{id}/status, DELETE /{id}                                                       | positions.read for reads, positions.manage for writes                                                                          |
| department-positions                                                    | GET, POST, PUT /{id}, PUT /{id}/status, DELETE /{id}                                                       | positions.read for reads, positions.manage for writes                                                                          |
| employment-types, employment-statuses                                   | GET, POST, PUT /{id}, PUT /{id}/status, DELETE /{id}                                                       | employment.read for reads, employment.manage for writes                                                                        |
| work-locations, separation-reasons                                      | GET                                                                                                        | employees.read                                                                                                                 |
| employees                                                               | GET, GET /directory, GET /{id}, POST, PUT /{id}, POST /{id}/archive                                        | employees.read for reads; writes need employees.manage and employees.private                                                   |
| employees/{id}/transfer, concurrent-employments, additional-assignments | POST                                                                                                       | employees.manage and active membership in the relevant companies (transfer also requires authority in the destination company) |
| companies                                                               | GET /available (any authenticated member), GET, GET /{id}, POST, PUT /{id}, PUT /{id}/status, DELETE /{id} | companies.read for reads, companies.manage for writes; creation also permits explicit `identity.group.write`                   |
| company-memberships                                                     | GET, PUT /{principalId}?isService=                                                                         | identity.users.read for reads, identity.group.write for writes; selected company only                                          |

The default organization seed creates one department `ADMIN` (Administration) and one position `MANAGER` (Manager) linked to it under company `DEFAULT` (Default Company). The seed also provides six employment types (Permanent, Contractual, Probationary, Casual, Job Order and Contract of Service), eight employment statuses (Active, Inactive, Suspended, On Leave, Resigned, Retired, Terminated and Separated) with default allowed transitions, Main Office, three separation reasons and ten document types. A single seeded employee with number `ADMIN-001` (System Administrator) is assigned to Administration/Manager with its initial assignment and status history. This minimal structure is what `--reference-only` maintains. A full setup run also seeds the client organization chart described in [default data seeding](docs/DEFAULT_DATA_SEEDING.md). Seeding is additive, so existing databases keep any additional departments, positions or employees already present.

1. Read reference IDs, then create an employee with employeeNumber, firstName, lastName, departmentId, positionId, employmentTypeId, employmentStatusId, originalHireDate and currentEmploymentStartDate. Use ISO dates. Optional `biometricsId` accepts up to 50 characters, preserves leading zeros, and must be unique within the company. Supervisor chains cannot contain cycles.
2. Create or update a user with that employeeId. A filtered unique index and a no-action foreign key protect the optional one-to-one link. Work email and account email are independent. An API adapter resolves employment eligibility without a module-to-module project reference.
3. Send the latest base64 rowVersion from GET with updates, user role replacements and employee archival. Reload after a 409 conflict. PUT replaces the supplied resource. Employee updates invalidate linked sessions. Archived employees are excluded unless includeArchived=true. The employees.private permission controls birth date, nationality, sex and civil status.
4. Linked accounts cannot sign in before the current employment start, from the separation date onward (UTC), with Separated status, or after archival. Active and On Leave permit access. The independent bootstrap account cannot be linked to an employee.

### Navigation

Navigation stores menu sections and items in the `Navigation` schema and serves the portal's database-driven sidebar and breadcrumbs. The initial seed creates two sections and 32 items:

- `Workspace`: Dashboard; **Organization** (Departments, Positions, Employees, Employment Classification, Companies); **Approval Management** (Approval Inbox, Approval Workflows); **Leave Management** (Leave Types, Leave Balances, Leave Administration, My Balances, My Leave); **Workshift & Schedules** (Working Calendar, Shift Definitions, Schedule Patterns, Schedule Administration, My Schedule, Change Schedule); **Timekeeping** (Attendance Overview, Biometrics Data, Attendance Applications); and **Navigation** (Menu Items).
- `Administration`: an `Administration` group containing Users, Roles, Permission, Service Accounts and Audit Log.

All endpoints start with `/api/navigation`.

| Endpoint               | Permission                 | Purpose                                                                                                        |
| ---------------------- | -------------------------- | -------------------------------------------------------------------------------------------------------------- |
| GET /tree              | Any authenticated user     | Current user's active sections and visible items. Groups with no visible children are omitted.                 |
| GET /sections          | navigation.menus.read      | List all sections with item counts.                                                                            |
| POST /sections         | navigation.sections.manage | Create a section (`code`, `label`, `description`, `sortOrder`, `isActive`).                                    |
| PUT /sections/{id}     | navigation.sections.manage | Replace a section; include its base64 `rowVersion`.                                                            |
| DELETE /sections/{id}  | navigation.sections.manage | Delete an empty section only.                                                                                  |
| POST /sections/reorder | navigation.sections.manage | `sectionIds` must list every section once; applied atomically.                                                 |
| GET /items             | navigation.menus.read      | List all items with permission codes and row versions.                                                         |
| POST /items            | navigation.menus.manage    | Create an item.                                                                                                |
| PUT /items/{id}        | navigation.menus.manage    | Replace an item; include its base64 `rowVersion`.                                                              |
| DELETE /items/{id}     | navigation.menus.manage    | Delete a non-system item that has no children.                                                                 |
| POST /items/reorder    | navigation.menus.manage    | `items` must list every item once as `{ id, menuSectionId, parentMenuItemId, sortOrder }`; applied atomically. |
| GET /options           | navigation.menus.read      | Active permissions, active roles and allowed internal routes for editor pickers.                               |
| POST /preview          | navigation.preview.read    | `roleIds` selects active roles; returns their combined permission codes and the resulting menu tree.           |
| GET /audit             | navigation.audit.read      | Paged append-only audit history; query filters `entityType`, `action`, `search`, `page` and `pageSize`.        |

Item requests carry `code`, `label`, `description`, `menuSectionId`, optional `parentMenuItemId`, PascalCase Lucide `icon`, `menuType` (`1` Group, `2` InternalLink, `3` ExternalLink), `route` or `externalUrl`, `permissionMatchMode` (`1` All, `2` Any), `permissions` (active permission codes), `sortOrder`, `isActive`, `isVisible`, `isSearchable` and `openInNewTab`. An item with no permissions is shown to any signed-in user; `All` requires every assigned permission and `Any` requires at least one. Only active, visible items in active sections appear in the tree.

Rules enforced by `NavigationService`:

- Internal routes must be registered in `NavigationRouteCatalog.Routes`: `/dashboard`, `/account`, `/users`, `/identity/roles`, `/identity/permissions`, `/identity/service-accounts`, `/identity/audit`, `/organization/employees`, `/organization/companies`, `/organization/departments`, `/organization/positions`, `/organization/employment-classifications`, `/navigation/menus`, `/approvals/workflows`, `/approvals/inbox`, `/leave/policies`, `/leave/calendar`, `/leave/balances`, `/leave/balances/admin`, `/leave/applications`, `/leave/administration`, `/scheduling/shifts`, `/scheduling/patterns`, `/scheduling/administration`, `/scheduling/mine`, `/scheduling/calendar`, `/scheduling/changes` and `/timekeeping/attendance`.
- External links must be absolute HTTPS URLs without user info or loopback hosts. Only group items may be parents; parents must be in the same section and cycles are rejected.
- The seeded system items (`Dashboard`, the `Administration` group and `Menu Items`) cannot change code, menu type or internal route, cannot be deactivated, hidden or deleted, and must remain in an active section under an active and visible group parent. A section containing a system item cannot be deactivated. Sections and items with children cannot be deleted until their children are moved or removed.
- Writes validate row versions and reject stale updates with `409`. Section and item creates, updates, deletes, reorders and cross-section moves append audit snapshots with the acting user and correlation ID. `NavigationDbContext` rejects edits or deletes of audit rows.
- Navigation seeding is idempotent: rerunning setup restores missing seeded sections/items and moves untouched default items into their current groups and order, while leaving existing labels, descriptions, permissions, icon choices and other customizations unchanged.

Organization, Identity and Timekeeping contain AuditLogs with UTC timestamps, actor when known, action, record keys and modified field names. Identity also records authentication events. Organization appends `EmployeeBiometricIdAssignments` when a biometrics ID is first assigned and audits change summaries without recording the biometrics ID value. Navigation keeps its own append-only `NavigationAuditLogs` table. Audit entries exclude credential and HR field values.

## Troubleshooting

| Symptom                         | Check                                                                                                                 |
| ------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| API exits before listening      | Check the signing key, issuer, audience, lifetime and Development launch profile.                                     |
| Health succeeds but login fails | Check SQL connectivity, the migration target and administrator setup. Five failed attempts trigger temporary lockout. |
| Browser blocks requests         | Match the browser origin to `Cors__Origin`. Restart the API after changing configuration.                             |
| HTTP 401 or 403                 | Sign in again after session invalidation. For 403 check effective grants and required password changes.               |
| HTTP 409 on save                | Reload the record and its row version. Check unique usernames, email addresses and employee links.                    |

## Repository hygiene

Review `git status --short --untracked-files=all` and `git diff --cached` before committing. Keep the solution, project files, shared configuration, setup script, migrations and tests in Git. The [ignore rules](.gitignore) exclude the nested frontend, build outputs, local secrets, backups, exports and publish profiles. Git ignores do not protect tracked files or control publish output. If a credential is exposed, revoke or rotate it immediately and follow the team's incident process.

## Employee assignments and employment history

Open an employee’s details to see both timelines. From there, use **Change assignment** for a department, position, immediate supervisor or employment type change. Use **Change employment status** for a configured status transition. Both actions require a reason, an effective date and the latest employee row version.

| Method | Path under `/api/organization/employees/{id}` | Access                                     |
| ------ | --------------------------------------------- | ------------------------------------------ |
| GET    | `/assignments`                                | Scoped `employees.read`                    |
| GET    | `/employment-history`                         | Scoped `employees.read`                    |
| POST   | `/assignments`                                | `employees.manage` and `employees.private` |
| POST   | `/employment-history`                         | `employees.manage` and `employees.private` |

Assignment dates are inclusive. A new assignment ends its predecessor on the previous day. A replacement must start after the existing assignment began. Status transitions append history independently of the assignment. Both write operations update the employee snapshot in the same transaction as history and invalidate linked access. Changes can be effective today or earlier, subject to the existing history and employment start date. Future scheduling is outside this phase.

Standard employee edits still record changed assignment or status fields with the effective date inferred from the edit. Use the dedicated movement dialogs when you need to control the date and record a reason. The optional Personnel Actions reference is reserved for correlation. It carries no approval authority.

The `AddEmployeeAssignmentsAndHistory` Organization migration creates both tables and uses the existing employee snapshot as a baseline. It preserves employee IDs and links. The baseline does not reconstruct earlier movements. Review and apply it using the [database setup guide](docs/FRESH_MIGRATION_AND_DATABASE_SETUP.md) before deploying the Phase 6 API.

## Employee 201 records, documents and access scopes

The portal shows the unified Employee 201 profile at `/organization/employees/{id}`. It uses the same `/api/organization/employees/{id}` base path as the employee snapshot. All writes require the latest base64 `rowVersion` and return `409` when it is stale. Archived employees stay readable but reject writes.

| Area                                                                                                                                                          | Path under `/api/organization/employees/{id}`                                                                                                                    | Permissions                                                               |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| Profile                                                                                                                                                       | GET `/profile`                                                                                                                                                   | employees.read and employees.private                                      |
| Personal and contact                                                                                                                                          | PUT `/personal-information`, `/contact-information`                                                                                                              | employees.manage and employees.private                                    |
| Addresses, emergency contacts, family members, government identifications, education, work experience, eligibilities, licenses, trainings, skills, references | POST, PUT `/{item}`, DELETE `/{item}`                                                                                                                            | employees.manage and employees.private                                    |
| History                                                                                                                                                       | GET `/assignments`, `/employment-history`                                                                                                                        | employees.read and employees.history.read                                 |
| Completeness                                                                                                                                                  | GET `/completeness`                                                                                                                                              | employees.read                                                            |
| Documents                                                                                                                                                     | GET `/documents`, GET `/documents/{documentId}`, GET `/documents/{documentId}/versions/{versionId}/content`                                                      | employees.read and employees.documents.read                               |
| Document writes                                                                                                                                               | POST `/documents`, POST `/documents/{documentId}/replace`, PUT `/documents/{documentId}`, PUT `/documents/{documentId}/status`, DELETE `/documents/{documentId}` | employees.read and employees.documents.manage                             |
| Document types                                                                                                                                                | GET, POST, PUT, DELETE under `/api/organization/document-types`                                                                                                  | employees.documents.read for reads, employees.documents.manage for writes |

Access rules:

- Scope grants restrict what a user can read. For example, a department-scoped `employees.read` grant limits the employee list, directory, profile, history and documents to employees in that department. Team scope includes the caller and direct reports. Own scope includes only the caller's linked employee record.
- `employees.private` limits private fields (birth date, sex, civil status and nationality) to employees inside its scope. List, directory and detail responses mask those fields outside the scope.
- `employees.identifiers.read` unmasks government identification numbers. Without it, numbers show only the last four characters with a `****` prefix and `identifiersMasked` is `true`.
- `employees.history.read` limits assignment and employment status history. `employees.documents.read` limits document metadata and file content.
- Reads of profiles, assignment history, employment history and document content append audit entries with the actor and record key only. Audit entries do not include HR values or file contents.
- Writes require global `employees.manage` and `employees.private` (or global `employees.documents.manage` for documents). Scoped write grants do not authorize writes.
- `GET /completeness` reports the completion of the sections the caller can access: personal information (personal details, contact, address, emergency contact, government identification), employment information (master details and active assignment) and supporting documents (active, unexpired documents for each active required document type).

Employee document files are private and stored outside any public web root. Supported formats are PDF, JPEG, PNG and DOCX. The API checks file signatures and rejects executable or script content. Configure storage with `Documents:StoragePath`, `Documents:MaxFileSizeBytes` and `Documents:MaxVersionsPerDocument`. Back up the storage folder together with the database.

Employee self-service reuses Employee Files at `/organization/me`, linked from My Account. Grant `employees.documents.self.read` and, for permitted submissions, `employees.documents.self.manage` at `Own` scope. The API derives the employee from the authenticated context; administrators must explicitly enable `AllowsEmployeeSelfService` on document types employees may view or submit. Employees can upload, submit corrections and renew expired or expiring documents, but cannot edit HR metadata, archive or verify records.

The Organization migrations for these features are `AddEmployeeProfilePhoto`, `AddEmployeeAssignmentsAndHistory`, `AddEmployeeProfileRecords`, `AddEmployeeProfessionalBackgroundRecords`, `AddEmployeeDocumentManagement`, `AddCompanyOwnershipAndSharedPersons`, `AddCompanyLogoUrl`, `AddEmployeeBiometricIds` and `AddEmployeeDocumentSelfService`. Apply them with the setup console or `dotnet ef database update` before using the profile, history, document, multi-company or biometric endpoints. Employee documents and company logos use the same private storage folder configured by `Documents:StoragePath`; back up that folder with the database.

## Biometric employee mapping and raw attendance

Employee `BiometricsId` is a nullable, trimmed `nvarchar(50)` value whose leading zeros are preserved. It is unique within a company through a filtered index, and every new assignment appends ownership to `EmployeeBiometricIdAssignments`. A biometrics ID previously assigned to another employee in the same company cannot be reused, even after it is cleared from that employee. Changes require the existing employee write permissions (`employees.manage` and `employees.private`) and emit audit entries.

Timekeeping stores raw punches in `Timekeeping.time_in_out` with a composite primary key and unique source identity `(CompanyId, SourceSystem, SourceInstance, SourceTransactionId)`. Imported rows copy the source `emp_code`, original local `punch_time` and terminal fields, and also store an explicitly converted UTC `punch_time_utc` plus the source time zone. Rows are append-only at the persistence guard and repository level; unresolved `emp_code` values stay stored with a null `employee_id` and never match another company. Matching uses exact company-scoped employee Biometrics IDs, and a previously resolved `employee_id` is not rewritten by later imports. The first source implementation reads the local temporary table through `IRawAttendanceSource`; actual ZKBioTime synchronization is not implemented yet.

The attendance read API requires exactly one selected company in `X-Company-Id`, `timekeeping.attendance.read`, and the existing own, team, department or company read scopes:

| Endpoint | Permission | Purpose |
| --- | --- | --- |
| GET `/api/timekeeping/attendance` | `timekeeping.attendance.read` | Paged read-only raw punches; optional `employeeId`, inclusive `fromDate`/`toDate` on the original local punch date, `page` and `pageSize` (max 100). |
| GET `/api/timekeeping/attendance/options` | `timekeeping.attendance.read` | Visible employee filter options with biometrics IDs and the company source time zone. |

Global readers see all company rows including unmatched punches. Scoped readers see only rows for employees in their scope; requesting an out-of-scope employee returns an empty page. Rows from `source_system = Simulation` include `isSimulated: true`.

Apply the additive `AddEmployeeBiometricIds` Organization migration and `InitialTimekeeping` Timekeeping migration using the [database setup guide](docs/FRESH_MIGRATION_AND_DATABASE_SETUP.md). Development simulation seeding is described in [Biometric employee mapping and raw attendance](docs/BIOMETRIC_ATTENDANCE.md). DTR calculations, attendance corrections, overtime, lateness, undertime, payroll and live ZKBioTime synchronization are intentionally not part of this foundation.

## Multi-company foundation

Organization data and employment are owned by a company. Existing employee IDs remain company employment IDs, with a shared person identity linking concurrent employment. Existing profile, document and history links retain their IDs and original company ownership.

Send `X-Company-Ids` on combined read requests; every company must be active, authorized, and grant the requested permission. Single-company requests continue to use `X-Company-Id`. Writes always use one explicit `X-Company-Id`. The portal stores read selection and a separate write-company choice. `/api/users/me` currently returns a union of selected-company permissions, while backend policies require each selected company to grant the operation; this can produce visible controls that receive a 403. Company logos use authenticated PNG/JPEG upload, replacement, retrieval and removal, with a 2 MB limit and private file storage alongside employee documents. Apply the additive `AddCompanyLogoUrl` Organization migration before deploying.

See [ownership, permissions, employment and future-module boundaries](docs/MULTI_COMPANY.md) and [Windows CMD migration commands](docs/FRESH_MIGRATION_AND_DATABASE_SETUP.md). Payroll, statutory and reporting remain future modules; company country, currency and time-zone settings do not implement calculations or compliance rules.

## Onboarding Management

See [Onboarding Management](docs/ONBOARDING_MANAGEMENT.md) for implementation progress and integration boundaries.

DatabaseSetup adds the onboarding schema and a starter checklist for companies without templates.

Employee Onboarding supports completed Recruitment hires and manually selected direct hires.

The onboarding checklist tracks assignment, due dates, task history, verified source requirements, and explicit waivers.

My Onboarding displays your own assignments and company-local deadline indicators.

Overview tracks onboarding progress and deadlines. Finalization validates mandatory tasks and records completion in Onboarding.

Onboarding rollout and full verification results are recorded in the [Onboarding Management guide](docs/ONBOARDING_MANAGEMENT.md).

## Performance Management

See [Performance Management](docs/PERFORMANCE_MANAGEMENT.md) for module boundaries, scoring rules, and the phase ledger.

Evaluation Templates provide company-scoped evaluation types, configurable rating values and thresholds, ordered weighted criteria, and immutable published revisions. Run DatabaseSetup to install the Performance schema and seed a five-point scale and draft templates for Annual Evaluation, Probationary Review, and Quarterly Check-In for each company.

Evaluation Periods configure dates and eligibility using a published template revision. Authorized HR users can assign employees individually or in bulk, extend deadlines with a reason, and manage assignment cancellation and reviewer changes in Employee Evaluations.

Goals and KPIs use the frozen KPI criterion weight. Employees and assigned reviewers can propose and agree targets, report achievement, and reference authorized Employee Files. Backend measurement rules derive progress, and HR amendments require a recorded reason.

My Performance lets employees record, save, and submit self-assessments for their company employment. Reviewers and authorized HR see submitted versions and can return a submission for correction with a reason.

Employee Evaluations includes an assigned supervisor queue, criterion comparison, KPI verification, and backend-calculated weighted rating previews. Supervisor submissions and correction cycles preserve the original inputs and scoring results.

Final review preserves the supervisor score, records authorized adjustments and their reasons, and routes configured evaluations through Centralized Approvals. HR releases finalized results to the employee's My Performance workspace for receipt acknowledgment and optional disagreement.

Improvement Plans track documented concerns, measurable objectives, support, reviews, employee acknowledgment, and audited closure. A plan can reference a finalized evaluation for the same employment.

Performance Overview reports company evaluation progress and released ratings in compatible, sufficiently sized cohorts. Employee 201 exposes authorized performance history. Personnel can prepare a movement from an eligible reference, and Offboarding links to open evaluations for review and documented disposition.

## Offboarding Management

See [Offboarding Management](docs/OFFBOARDING_MANAGEMENT.md) for module ownership and delivery progress.

Offboarding Templates use existing separation reasons, company applicability, ordered tasks and non-overwriting starter seeding.

Separation Requests use centralized approval cycles and separate HR authority. Optional notice guidance is set per company and reason through Offboarding:Companies:<company-id>:NoticeDays:<reason-id>.

Employee Offboarding initializes company-scoped clearance records from duly authorized requests, discovered Personnel contract or Employee Relations dismissal sources, or documented HR authority, snapshotting template tasks and preventing duplicate active or source cases.

Clearance tasks support categorized, department-aware assignment with instructions and due dates; start, complete, reassign, waive, and reopen actions with history and row-version concurrency; derived overdue; and source readiness checks across Personnel contracts, Employee Files, Identity accounts, Leave, and Scheduling. Source-verified completion cannot bypass readiness, and waivers require an authorized reason. The Employee Offboarding workspace provides filtered checklists, departmental summaries and clearance history.

My Offboarding (`/offboarding/mine`, permission `offboarding.self.own`) lets an employee complete their own manual tasks and acknowledgments, open their Employee Files workspace, see pending and overdue task indicators, and draft or submit an optional exit interview. HR can record, review, and close exit interviews. Restricted HR interview notes require `offboarding.confidential` and are masked from employees and non-confidential HR readers; exit feedback is voluntary and never blocks separation or clearance.

Final clearance review validates mandatory checklist and source requirements before execution. The authorized due queue separates on the company-local effective date through Organization, reconciles Personnel and Leave via their owning services, records Scheduling follow-up, and revokes only the separated company's employment access. Execution checkpoints support safe retry; unresolved obligations and the Payroll handoff remain visible until authorized closure. See the [Phase 6 lifecycle and integration boundaries](docs/OFFBOARDING_MANAGEMENT.md#final-clearance-and-effective-separation).

The company-scoped Offboarding Overview (`/offboarding/overview`) summarizes pending requests, upcoming separations, active cases, clearance workload, completed clearances, executions and unresolved follow-ups, with 12-month separation summaries and links to existing workspaces.

## Benefits Management

See [Benefits Management](docs/BENEFITS_MANAGEMENT.md) for module ownership, boundaries, rules and the phase ledger.

Employee Benefits includes company-administered entitlement balances, period and transaction history, and reasoned adjustments. Apply `AddBenefitEntitlements` before opening the workspace. Grant `benefits.entitlements.read` for balances and history and `benefits.entitlements.manage` for configuration and adjustments.

Benefit Requests supports enrollment and dependent requests, benefit applications, reimbursements, and financial assistance. Apply `AddBenefitRequests` and `RegisterBenefitRequestApproval`. Publish a Centralized Approvals workflow for the Benefit Request type when plan rules require approval. Grant `benefits.sensitive.read` to authorized claims staff and `benefits.settlement.manage` to staff who confirm settlement references.

My Benefits uses the authenticated employee's selected company and linked employment. It shows eligibility, coverage and dependent history, entitlement balances, masked statutory verification, and request status. Employees with `benefits.self.own` can submit requests and select existing evidence through their own Employee Files access.

Employee Benefits includes coverage review for expiring enrollments, renewal dates, changed eligibility, and separation. It also lists eligible employments awaiting enrollment and recent hires with statutory verification due. Source references respect the user's access to Recruitment, Onboarding, Personnel, Offboarding, and finalized Performance records.

Benefits Overview reports current coverage, outstanding requests, configured premium commitments, posted utilization, and confirmed claim settlements. Employee 201 links authorized users to source history and printable summaries. Apply `AddBenefitHandoffs` to prepare versioned Payroll and Finance records. The pending CSV carries source IDs and effective dates. Handoff preparation and export leave claim settlement to the separate confirmation workflow.

Benefit Plans provides company-scoped categories, types, providers and plan configuration with Draft, Published and Inactive lifecycle states. Publishing freezes an immutable revision with category, type and provider name snapshots; editing a published plan creates a new draft without altering earlier revisions. DatabaseSetup installs the `benefits` schema, seeds the default categories and types, a starter provider and a draft HMO plan per company. Apply the additive `AddBenefitCatalog` and `AddBenefitEligibilityAndMemberships` migrations before deploying.

Plan eligibility supports company directory criteria (departments, positions, employment types and statuses), minimum tenure, regularization requirements, waiting periods, deterministic previews, published-plan discovery for employees and audited individual Allow/Deny exceptions. Allow exceptions compute the eligible date from the latest of the exception start, current employment start, and plan start, then add the waiting period. Employee Benefits adds metadata-only statutory membership records for SSS, PhilHealth, Pag-IBIG and ECC referencing existing Organization government identification records; list and detail responses expose only masked numbers and hide linked government ID identifiers and sensitive metadata unless the user holds `benefits.sensitive.read`, and no contribution rates or amounts are calculated or stored. Authorized users reveal a number only through `POST /api/benefits/memberships/{id}/reveal`, which writes a `GovernmentIdentificationRevealed` audit log entry without storing the number in the log. The Benefit Plans workspace configures eligibility criteria with preview and exception dialogs, and Employee Benefits provides employee eligibility discovery plus statutory membership maintenance with masked government IDs and explicit reveal. Apply the additive `AddBenefitEnrollments` migration for enrollments, dependent coverage snapshots, premium arrangements, status history and bulk enrollment validation. Employee Benefits also provides the enrollment workspace with individual and bulk enrollment, published plan revision selection, dependent coverage snapshots, premium arrangements, status transitions and history.

Benefit plans validate coverage requirements by administration method: government statutory, non-monetary, and membership-tracking types do not require a coverage amount, and configuration supports non-monetary and membership-tracking administration methods, percentage-of-premium contributions, optional concurrent-coverage allowance by category, and restricted dependent relationships. Enrollment dependent coverage records optional start and end dates and a coverage limit, validated against the dependent relationship, enrollment dates, and plan limit; enrollment and dependent writes run in company transactions and enrollment creation supports idempotency keys. Apply the additive `AddBenefitCoverageControls` migration for the dependent coverage columns and the expanded administration method constraint. DatabaseSetup seeds 11 default categories and 8 default types, one provider, and one starter draft plan per company. The updated plan and enrollment controls are configured in the Benefit Plans and Employee Benefits workspaces. Employee Benefits enrollment detail and history include dependent coverage dates and limits, dependent add/edit and new-enrollment dependent selections collect and validate those controls against plan relationships, dependent limits and coverage limits, and dependent details/maintenance remain gated by `benefits.sensitive.read`.
