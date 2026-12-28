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
| 0 | Commit introducing this assessment | Existing scaffold inspected | Architecture and Git baselines verified |
| 1–15 | Pending | Pending | Start with company settings and pipelines, then add lifecycle features in order |
