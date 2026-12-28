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
| 1 | Commit introducing the foundation | `8047f8e` | Company references, pipeline configuration, permissions, menu and schema |
| 2–15 | Pending | Pending | Start with manpower requests and centralized approval integration |

## Phase 1 — Company settings

DatabaseSetup creates the `recruitment` schema through `RecruitmentDbContext` and seeds nine categories for existing companies. It fills in missing stable codes and the `STANDARD` pipeline while preserving edits and inactive rows. Rerun setup to seed defaults for a newly created company. The standard pipeline follows Applied through Hired. Rejection, withdrawal and offer decline reasons are separate reference types for future terminal outcomes.

The API uses a single selected company. `recruitment.settings.read` allows lists and `recruitment.settings.manage` allows writes, with a company-wide grant and an authorized write company. Settings are available at `/api/recruitment/settings/references/{kind}` and `/api/recruitment/settings/pipelines`. Writes use POST for creation and PUT with the record ID and row version for updates. Codes are normalized and immutable. SQL Server enforces company-specific code uniqueness and same-company pipeline relationships. The service checks distinct stages, active status and ordering in one transaction. Changes write identifiers and field names to the existing audit mechanism.

Each pipeline edit increments its revision. The vacancy/application phases will use this revision to snapshot stage configuration at application creation. The Phase 1 migration is additive and includes only the `recruitment` schema. Its idempotent SQL and model snapshot were checked. Tests used an isolated LocalDB database.

Phase 1 checks passed for the API and DatabaseSetup builds, seven Recruitment and Navigation integration tests, three Navigation API tests, two architecture tests, and the frontend build, feature lint and module registration test.
