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

`AddCodeOfConduct` is additive and adds policy, policy-version, violation-category, and policy-offense tables to the same `EmployeeRelations` schema.

## Phase 3 — Incident Reports

Phase 3 adds incident reports, participants, witnesses and confidential attachment metadata.

- Reports use Draft, Submitted, UnderReview, Accepted, Dismissed and ConvertedToCase lifecycle states.
- Only draft reports can be edited; submission and assessment require their respective granular permissions.
- Confidential PDF, JPEG, PNG and DOCX attachments are limited to 10 MB and stored outside public web roots.
- Incident evidence is private; listing/downloading requires incident read permission and company scope.
- Dismissal requires a reason. Missing evidence or unverified allegations do not establish guilt.

## Phase 4 — Disciplinary Cases

Phase 4 adds disciplinary cases, linked incidents, assignments and immutable timeline history.

- Separate respondent proceedings are supported by one case per respondent.
- Confidential case access requires `employee-relations.cases.confidential-read`; general employee permissions do not grant case access.
- Assignments deactivate prior active assignment records and set the case to UnderInvestigation.
- Authorized closure is recorded with closure reason and remarks.

## Phase 5 — Notices to Explain

Phase 5 adds NTE notices, service records and employee explanations.

- Draft notices calculate the configured response deadline; verified service recalculates it from the service date.
- Issued notices are immutable as historical records; service records and explanations are append-only.
- Employees submit explanations only through their own-notice permission and identity-matched respondent scope.
- Missing explanations do not establish guilt.

## Phase 6 — Investigations and Notices of Decision

Phase 6 adds investigation records, separate findings and evidence, and Notices of Decision.

- Findings support substantiated, unsubstantiated and inconclusive statuses.
- Decision drafts are immutable once issued or cancelled.
- Decision issuance and service remain separate authorized operations.

## Phase 7 — Disciplinary Actions

Phase 7 adds disciplinary action records, effective dates, execution state and immutable history.

- Execution is separate from decision approval.
- Action execution does not directly mutate Personnel or Organization records in this foundation phase.
- Scheduled, executed, failed and cancelled outcomes are idempotent and audited by action history.

## Phase 8 — Overview and Case History

Phase 8 adds authorized overview counters and chronological case history.

- Overview metrics are scoped to the selected company and its case confidentiality permissions.
- No confidential details are exposed in summary cards.
- History queries filter by respondent employee when supplied and return append-only case timeline entries.

## Phase 9 — Final Integration and Verification

Phase 9 reconciles the complete Employee Relations module for final delivery.

- Backend solution build and full unit, integration, API and architecture test suites completed.
- Frontend lint and production build completed; the serial frontend suite passed except for one employee-directory test that passed in isolation.
- Employee Relations EF migration model has no pending model changes.
- Navigation, permissions and company context are registered for overview, history and all operational routes.
- My Notices is restricted to the authenticated company's linked employee employment ID.
- Live disciplinary action integration with Personnel and Organization mutation is not applied by this implementation; action execution remains explicit, auditable and separated from final personnel changes.

## Phase 10 — Integration Completion

- Notice to Explain and Notice of Decision are registered as centralized Approvals application types. Draft records can submit for approval, approval outcomes update issued/authorized state, and issuance remains blocked until approval.
- Approval recovery and duplicate processing use submission keys and approval status/outcome guards.
- Disciplinary actions use an explicit personnel integration boundary. Warning/reprimand records are completed without salary, attendance or organization mutation. Suspension and dismissal recommendations remain pending manual processing and are never auto-executed.
- Action execution requires an issued, served Notice of Decision and an effective date no later than the company-local current date.
- My Notices is restricted to the authenticated company's linked employee employment ID.

## Phase 2 — Code of Conduct

Phase 2 adds `ConductPolicy`, `ConductPolicyVersion`, `ViolationCategory`, and `PolicyOffense`.

- Draft policies retain an editable current version; publishing freezes the version and changes policy status to Published.
- Published policy versions are preserved as history and cannot be treated as mutable current drafts.
- Inactivating a policy is a status transition; it does not delete issued or historical policy references.
- Violation categories and offenses support company scope, active status, inclusive effective dates, severity, optional policy/version linkage and recommended sanction references.
- Recommended sanctions are advisory data only and never automatically determine disciplinary outcomes.
- UI: `/employee-relations/code-of-conduct`.

## Verification

- Backend build: `dotnet build HrisSys.slnx -c Release --no-restore`
- EF model: `dotnet ef migrations has-pending-model-changes --context EmployeeRelationsDbContext -p src\Modules\EmployeeRelations\EmployeeRelations.Infrastructure -s src\HrisSys.Api`
- Focused domain tests: `dotnet test tests\HrisSys.UnitTests -c Release --filter "FullyQualifiedName~EmployeeRelationsReferenceTests"`
- Frontend: `npm run lint`, `npm run build`, and focused Vitest tests.
