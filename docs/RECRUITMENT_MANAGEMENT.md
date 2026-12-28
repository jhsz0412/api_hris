# Recruitment Management

## Phase 0 — Architecture assessment

Both repositories started clean on `dev` and matched `origin/dev`. Backend baseline `bfed657`, frontend baseline `8477f8a`. The four Recruitment projects already exist in the solution. The frontend already registers a Recruitment feature with no routes. Neither scaffold has ATS use cases, persistence, or navigation entries. Extend those scaffolds in place.

| Owner | Reuse and integration boundary |
| --- | --- |
| Organization | Resolve company, local dates, departments, positions, employment types and active employment through application services and directories. `EmployeeService.SaveAsync` owns employee creation and number validation. `ICompanyEmploymentService` owns transfers, concurrent employment and additional assignments. |
| Identity and Navigation | Use the API company context, authenticated session, company-scoped grants, Identity permission registry and Navigation seeder. Resolve internal applicants from their current company employment. Employee account provisioning stays an authorized Identity action. |
| Approvals | Use `IApprovalConsumerService`, registered source adapters and `IApprovalOutcomeHandler`. Commit source intent before submission, keep the submission key stable across retries and apply terminal outcomes with an idempotent receipt. Approval outcomes are Approved, Rejected and Cancelled. A return for corrections needs its own Recruitment action and cycle rules. |
| Personnel Management | Use the contracts and movement application layer and company employment directory. An accepted offer can feed an authorized contract draft. Contract approval, signing and activation remain Personnel operations. Internal moves stay in the movement workflow. |
| Employee Files and Employee 201 | Use Organization document types, restrictions, private storage and review/verification conventions. Ownership stays with the candidate before conversion. The existing employee document operation takes an uploaded stream. Add an authorized, idempotent import or reference operation before conversion can reuse file bytes and carry verification provenance. Employee 201 discovers the resulting authorized Employee Files records. |
| Attachment storage and audit | Reuse `IFileStorage`, `DocumentFileValidation`, scanning hooks and private storage settings, as the Personnel adapter does. Keep Recruitment attachment metadata and audit ownership in its own schema. Resolve access before reading storage. Use existing EF audit/concurrency and API error conventions. |
| Notifications | The Notifications projects are scaffolds. Plan for manual communications with templates and accurate status until a delivery integration exists. |

Hiring must resolve an existing person and company employment before any create, because a candidate email or name alone is insufficient proof of identity. Preserve explicit candidate-to-employment linkage and stable conversion IDs. Review ambiguous matches, resolve existing internal employment through Personnel, and coordinate the Organization create/import and Recruitment headcount update with recoverable receipts. Candidate, offer and evaluation records remain Recruitment-owned with separate access rules from Employee 201.

## Progress

| Phase | Backend | Frontend | Status |
| --- | --- | --- | --- |
| 0 | `708032e` | Existing scaffold inspected | Architecture and Git baselines verified |
| 1 | `baf3475` | `8047f8e` | Company references, pipeline configuration, permissions, menu and schema |
| 2 | Commit introducing manpower requests | `8d96361` | Request drafts, approval and return, company queue, compensation permissions, attachment access |
| 3–15 | Pending | Pending | Derive vacancies from approved manpower requests |

## Phase 1 — Company settings

DatabaseSetup creates the `recruitment` schema through `RecruitmentDbContext` and seeds nine categories for existing companies. It fills in missing stable codes and the `STANDARD` pipeline while preserving edits and inactive rows. Rerun setup to seed defaults for a newly created company. The standard pipeline follows Applied through Hired. Rejection, withdrawal and offer decline reasons are separate reference types for future terminal outcomes.

The API uses a single selected company. `recruitment.settings.read` allows lists and `recruitment.settings.manage` allows writes, with a company-wide grant and an authorized write company. Settings are available at `/api/recruitment/settings/references/{kind}` and `/api/recruitment/settings/pipelines`. Writes use POST for creation and PUT with the record ID and row version for updates. Codes are normalized and immutable. SQL Server enforces company-specific code uniqueness and same-company pipeline relationships. The service checks distinct stages, active status and ordering in one transaction. Changes write identifiers and field names to the existing audit mechanism.

Each pipeline edit increments its revision. The vacancy/application phases will use this revision to snapshot stage configuration at application creation. The Phase 1 migration is additive and includes only the `recruitment` schema. Its idempotent SQL and model snapshot were checked. Tests used an isolated LocalDB database.

Phase 1 checks passed for the API and DatabaseSetup builds, seven Recruitment and Navigation integration tests, three Navigation API tests, two architecture tests, and the frontend build, feature lint and module registration test.

## Phase 2 — Manpower requests

Recruitment generates a unique request number and records the requesting company employment. The Organization application layer supplies active departments, position assignments, employment types, replacement options and local business dates. The employee workspace limits new requests to the employee's department. Submission checks Organization's authorized headcount and current occupancy if a cap is configured. A replacement request names an employee in the same assignment and asks for one hire. A documented future separation can free the slot if it precedes the hiring date. Final assignment and vacancy reservations will need to recheck capacity when those features ship.

`/api/recruitment/manpower` serves the company queue and the caller's own requests (`mine=true`). Use `recruitment.manpower.own` with own or company scope for self-service. The company queue requires `recruitment.manpower.read` and writes use `recruitment.manpower.manage`. `recruitment.compensation.read` and `recruitment.compensation.manage` require separate company grants, including for group oversight. File access follows request access and records an audit event. Supporting files use the existing private storage, size limits, format checks and scanner hook. They remain Recruitment records. Production scanning depends on the configured scanner.

`MANPOWER_REQUEST` uses Approvals routing, snapshots, decisions and outcome delivery. Recruitment stores the submission key before calling Approvals and links the returned request. A missing workflow returns the request to the employee with a history entry. A manager return cancels the pending approval cycle, records a reason and allows a corrected submission with a new key. Approval and cancellation races follow the authoritative Approvals outcome. Confirmed approval is the only path to approved headcount. The worker resumes due intents using only the saved company and cycle. It retries with backoff. A unique outcome receipt and the request change commit together.

Migrations `AddManpowerRequests` and `RegisterManpowerApproval` add the four Recruitment tables and the Approvals registry entry. Isolated SQL Server tests cover missing workflow, compensation masking, ownership, request return, resubmission and repeated outcome delivery. Organization remains authoritative for the position establishment and current staffing. Phase 2 has no vacancies or hiring operations.

Phase 2 passed eleven targeted integration tests, seven targeted API tests, the DatabaseSetup build, and the frontend build, feature lint and module registration test. Both EF snapshots are current. The generated idempotent SQL was inspected.
