# Employee Relations

## Phase 1 foundation

Phase 1 establishes the Employee Relations module and company-scoped reference data.

- Module projects: `EmployeeRelations.Domain`, `EmployeeRelations.Application`, `EmployeeRelations.Infrastructure`, `EmployeeRelations.Presentation`.
- Database context/schema: `EmployeeRelationsDbContext`, `EmployeeRelations` SQL schema.
- Reference entities: Incident Types, Violation Classifications, Severity Levels, Disciplinary Action Types, and Case Closure Reasons.
- Permissions: `employee-relations.references.read` and `employee-relations.references.manage`.
- Navigation: `Employee Relations > Reference Data` at `/employee-relations/reference-data`.
- Concurrency: SQL Server `rowversion` and base64 API `rowVersion` values.
- Isolation: every reference row belongs to one company and create/read/write operations require exactly one selected company.
- Audit: inherited append-only `AuditLogs` records persist entity, record key and changed field names only.

## Reference API

| Resource | GET | POST | PUT | Status |
|---|---|---|---|---|
| Incident types | `/api/employee-relations/incident-types` | `/incident-types` | `/incident-types/{id}` | `/incident-types/{id}/status` |
| Violation classifications | `/api/employee-relations/violation-classifications` | `/violation-classifications` | `/violation-classifications/{id}` | `/violation-classifications/{id}/status` |
| Severity levels | `/api/employee-relations/severity-levels` | `/severity-levels` | `/severity-levels/{id}` | `/severity-levels/{id}/status` |
| Disciplinary action types | `/api/employee-relations/disciplinary-action-types` | `/disciplinary-action-types` | `/disciplinary-action-types/{id}` | `/disciplinary-action-types/{id}/status` |
| Case closure reasons | `/api/employee-relations/case-closure-reasons` | `/case-closure-reasons` | `/case-closure-reasons/{id}` | `/case-closure-reasons/{id}/status` |

Create/update body: `{ code, name, description, isActive, rowVersion }`. `rowVersion` is required for updates and status changes. Codes are trimmed, normalized for uniqueness, limited to 30 characters, and must start with a letter or digit. Names are limited to 100 characters and descriptions to 500 characters.

## Seeder

`EmployeeRelationsReferenceSeeder` adds missing defaults per company without overwriting existing customized or inactive records. Rerunning setup is idempotent.

## Migration

`20261228110210_InitialEmployeeRelations` is additive and creates the `EmployeeRelations` schema plus five reference tables and audit log storage. It does not apply live changes or modify existing module tables.

## Verification

- Backend build: `dotnet build HrisSys.slnx -c Release --no-restore`
- EF model: `dotnet ef migrations has-pending-model-changes --context EmployeeRelationsDbContext -p src\Modules\EmployeeRelations\EmployeeRelations.Infrastructure -s src\HrisSys.Api`
- Focused domain tests: `dotnet test tests\HrisSys.UnitTests -c Release --filter "FullyQualifiedName~EmployeeRelationsReferenceTests"`
- Frontend: `npm run lint`, `npm run build`, and focused Vitest tests.
