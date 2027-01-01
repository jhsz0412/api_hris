# Recruitment Management

## Phase 0 — Architecture assessment

Both repositories started clean on `dev` and matched `origin/dev`. Backend baseline `bfed657`, frontend baseline `8477f8a`. The four Recruitment projects already exist in the solution. The frontend already registers a Recruitment feature with no routes. Neither scaffold has ATS use cases, persistence, or navigation entries. Extend those scaffolds in place.

| Owner | Reuse and integration boundary |
| --- | --- |
| Organization | Resolve company, local dates, departments, positions, employment types and active employment through application services and directories. `EmployeeService.SaveAsync` owns employee creation and number validation. `ICompanyEmploymentService` owns transfers, concurrent employment and additional assignments. |
| Identity and Navigation | Use the API company context, authenticated session, company-scoped grants, Identity permission registry and Navigation seeder. Resolve internal applicants from their current company employment. Employee account provisioning stays an authorized Identity action. |
| Approvals | Use `IApprovalConsumerService`, registered source adapters and `IApprovalOutcomeHandler`. Commit source intent before submission, keep the submission key stable across retries and apply terminal outcomes with an idempotent receipt. Approval outcomes are Approved, Rejected and Cancelled. A return for corrections needs its own Recruitment action and cycle rules. |
| Personnel Management | Use the contracts and movement application layer and company employment directory. An accepted offer can feed an authorized contract draft. Contract approval, signing and activation remain Personnel operations. Internal moves stay in the movement workflow. |
| Employee Files and Employee 201 | Candidate file ownership stays in Recruitment. After conversion, Employee Files exposes authorized, read-only source references; it does not duplicate document records or bytes. Employee 201 continues to discover the resulting authorized Employee Files records. |
| Attachment storage and audit | Reuse `IFileStorage`, `DocumentFileValidation`, scanning hooks and private storage settings, as the Personnel adapter does. Keep Recruitment attachment metadata and audit ownership in its own schema. Resolve access before reading storage. Use existing EF audit/concurrency and API error conventions. |
| Notifications | The Notifications projects are scaffolds. Plan for manual communications with templates and accurate status until a delivery integration exists. |

Hiring must resolve an existing person and company employment before any create, because a candidate email or name alone is insufficient proof of identity. Preserve explicit candidate-to-employment linkage and stable conversion IDs. Review ambiguous matches, resolve existing internal employment through Personnel, and keep employee creation in Organization. Candidate, offer and evaluation records remain Recruitment-owned with separate access rules from Employee 201.

## Progress

| Phase | Backend | Frontend | Status |
| --- | --- | --- | --- |
| 0 | `708032e` | Existing scaffold inspected | Architecture and Git baselines verified |
| 1 | `baf3475` | `8047f8e` | Company references, pipeline configuration, permissions, menu and schema |
| 2 | `46fade4` | `8d96361` | Request drafts, approval and return, company queue, compensation permissions, attachment access |
| 3 | `54718e3` | `00f8f28` | Approved demand, vacancy allocation and posting channels |
| 4 | `e16da07` | `93a12f4` | Candidate profiles, applications, duplicate review, consent and talent pool |
| 5 | Commit introducing careers | `abdefa7` | Public careers, verified external applications, internal opportunities and scoped tracking |
| 6 | `28ea0f5` | `b5849a6` | Complete: pipeline transitions, screening snapshots, activity history, recruiter assignment and reapplication policy |
| 7 | `1f79073` | `335e696` | Complete: interview scheduling, participant access, scorecard templates and independent evaluations |
| 8 | `4acc361` | `cb80fae` | Complete: candidate assessments and consent-gated background verification |
| 9 | `88d8e30` | `7fed3ae` | Complete: final selection, candidate comparison and centralized approval |
| 10 | `eafc06b` | `3779d0b` | Complete: job offers and candidate responses |
| 11 | `e78c4f6` | `9ae9102` | Complete: Employee Files access during pre-employment |
| 12 | `2ae5142` | `b6cbfa9` | Complete: external pre-employment document intake |
| 13 | `76cc091` | `fb34212` | Complete: explicit HRIS employment link and reserved headcount transfer |
| 14 | `eeac0d6` | `5f5f081` | Complete: authorized Employee Files source references without content duplication |
| 15 | Docs only | `d5305ef` | Complete: connected Personnel contract/onboarding workflow |

## Phase 1 — Company settings

DatabaseSetup creates the `recruitment` schema through `RecruitmentDbContext` and seeds nine categories for existing companies. It fills in missing stable codes and the `STANDARD` pipeline while preserving edits and inactive rows. Rerun setup to seed defaults for a newly created company. The standard pipeline follows Applied through Hired. Rejection, withdrawal and offer decline reasons are separate reference types for future terminal outcomes. Setup also adds three active interview scorecard templates per company — HR Screening, Technical Interview, and Panel Interview — mapped to the matching seeded interview types with three competencies each. Templates are skipped when a template with the same name already exists, preserving saved edits and deactivation.

The API uses a single selected company. `recruitment.settings.read` allows lists and `recruitment.settings.manage` allows writes, with a company-wide grant and an authorized write company. Settings are available at `/api/recruitment/settings/references/{kind}` and `/api/recruitment/settings/pipelines`. Writes use POST for creation and PUT with the record ID and row version for updates. Codes are normalized and immutable. SQL Server enforces company-specific code uniqueness and same-company pipeline relationships. The service checks distinct stages, active status and ordering in one transaction. Changes write identifiers and field names to the existing audit mechanism.

Each pipeline edit increments its revision. The vacancy/application phases will use this revision to snapshot stage configuration at application creation. The Phase 1 migration is additive and includes only the `recruitment` schema. Its idempotent SQL and model snapshot were checked. Tests used an isolated LocalDB database.

Phase 1 checks passed for the API and DatabaseSetup builds, seven Recruitment and Navigation integration tests, three Navigation API tests, two architecture tests, and the frontend build, feature lint and module registration test.

## Phase 2 — Manpower requests

Recruitment generates a unique request number and records the requesting company employment. The Organization application layer supplies active departments, position assignments, employment types, replacement options and local business dates. The employee workspace limits new requests to the employee's department. Submission checks Organization's authorized headcount and current occupancy if a cap is configured. A replacement request names an employee in the same assignment and asks for one hire. A documented future separation can free the slot if it precedes the hiring date. Final assignment and vacancy reservations will need to recheck capacity when those features ship.

`/api/recruitment/manpower` serves the company queue and the caller's own requests (`mine=true`). Use `recruitment.manpower.own` with own or company scope for self-service. The company queue requires `recruitment.manpower.read` and writes use `recruitment.manpower.manage`. `recruitment.compensation.read` and `recruitment.compensation.manage` require separate company grants, including for group oversight. File access follows request access and records an audit event. Supporting files use the existing private storage, size limits, format checks and scanner hook. They remain Recruitment records. Production scanning depends on the configured scanner.

`MANPOWER_REQUEST` uses Approvals routing, snapshots, decisions and outcome delivery. Recruitment stores the submission key before calling Approvals and links the returned request. A missing workflow returns the request to the employee with a history entry. A manager return cancels the pending approval cycle, records a reason and allows a corrected submission with a new key. Approval and cancellation races follow the authoritative Approvals outcome. Confirmed approval is the only path to approved headcount. The worker resumes due intents using only the saved company and cycle. It retries with backoff. A unique outcome receipt and the request change commit together.

Migrations `AddManpowerRequests` and `RegisterManpowerApproval` add the four Recruitment tables and the Approvals registry entry. Isolated SQL Server tests cover missing workflow, compensation masking, ownership, request return, resubmission and repeated outcome delivery. Organization remains authoritative for the position establishment and current staffing. Phase 2 has no vacancies or hiring operations.

Phase 2 passed eleven targeted integration tests, seven targeted API tests, the DatabaseSetup build, and the frontend build, feature lint and module registration test. Both EF snapshots are current. The generated idempotent SQL was inspected.

## Phase 3 — Requisitions, vacancies and job postings

An approved manpower request is the requisition. It keeps the department, position, employment type, authorized headcount and approved compensation range. A vacancy adds job content, work arrangement and location, dates, recruiter and hiring manager assignments and its selected Recruitment pipeline. Vacancies share requisition capacity. The serializable write checks all uncancelled allocations before creating or resizing a vacancy. Only cancellation releases its allocated slots. Closing preserves the allocation for a possible reopening. SQL also restricts reserved plus hired slots to vacancy headcount. Offer reservations and completed hires are handled in their later phases.

Independent internal or external channel records reuse vacancy content and dates. Company, vacancy, audience and channel identify a unique posting. Publish, unpublish, close and reopen actions preserve history and use row versions. Publication requires an open vacancy with capacity, an active pipeline and an application deadline that has not passed. The vacancy status and inclusive company-local window determine eligibility at preview. Careers endpoints and online applications follow in Phase 5.

Vacancies and postings have separate company-wide read and manage grants under `recruitment.vacancies.*` and `recruitment.postings.*`. A company compensation manager must authorize compensation visibility. The range comes from the approved requisition and stays protected by the separate compensation grant in staff previews. No public salary or vacancy endpoint ships in this phase.

Phase 3 passed eight targeted integration tests, three Navigation API tests, and the frontend build, feature lint and module registration test. The additive `AddVacanciesAndPostings` SQL and EF snapshot were verified. The SQL Server test checks concurrent allocation, replay, company isolation, publishing and compensation visibility.

## Phase 4 — Candidates and talent pool

Recruitment owns candidate profiles and job applications. One candidate can have several applications, with one active application per vacancy. Staff registration captures the vacancy pipeline revision and ordered stage snapshot at application time. Internal profiles reference the company employment and display its Organization name. Recruitment stores external contact and professional information once per candidate. Candidate files use the existing private storage, validation and scanning hook. A checksum prevents repeated uploads within the candidate profile, including profiles already linked in a merge.

Candidate search and duplicate proposals are company scoped. Normalized email or phone is a lead for review. Only a user with the separate merge grant can reconcile candidates, with a reason and concurrency checks on both profiles. A merge preserves the source profile and file origin, links both histories, moves current application ownership and retains the original candidate ID on each application. Active application collisions and legal holds block the merge.

The Talent Pool is a consented view of the candidate registry with company categories, availability and tags. Recording consent and changing retention or legal holds require `recruitment.candidates.privacy`. The privacy notice version and reason remain in history. Candidate notes allow an explicit confidential classification with separate read and manage grants. General company oversight does not imply those note grants. Archive retains data and files. No automatic disposal runs. Companies should confirm their lawful basis, retention periods and privacy notice before serving real applicants.

`AddCandidatesAndApplications` adds candidate and application tables, company keys and a unique active application index, and extends the reference kind constraint for talent pool categories. Nine targeted integration tests, three Navigation API tests, the API build, frontend build, feature lint and module registration test passed. The candidate SQL test covers contact matching, company isolation, explicit merge, document and application origins, consent, confidentiality and legal hold.

The generated idempotent migration SQL and EF model snapshot were verified against the additive schema changes. No candidate disposal or production data changes were run.

## Phase 5 — Careers and applications

`/careers/:company` lists company jobs whose external posting is published, vacancy and pipeline are active, capacity remains, and the application date is in the inclusive company-local window. It returns one result per vacancy across posting channels. The public DTO contains only posting content selected for publication, public Organization labels and an explicitly visible compensation range. Internal postings use separate authenticated endpoints. Public and internal applications use the same candidate and job application lifecycle.

Configure `Recruitment:Careers:Companies:<COMPANY_CODE>:PrivacyVersion` and `PrivacyNotice` for the employer's policy. This company-specific notice is required for public or internal application forms and submissions; it is not seeded because the employer must approve its own privacy wording. It is not required just to browse internal opportunities or view My Applications. Set `PublicEnabled` to true to expose that company's external careers. External applications also depend on the SMTP transport configured in `Identity:Recovery`; it sends a careers verification link without creating an Identity account. Configure `Cors:Origin` for the public frontend origin. Existing transport verification and browser request protections still apply. No privacy notice text, SMTP credentials or production company opt-ins are seeded.

The verification link is scoped to a company and posting, expires after 30 minutes and can complete one logical submission. Mail requests use IP and email rate limits. The posting and window are checked again in the application transaction. A successful response returns a 30-day opaque access code scoped to the applicant receipt. Tokens are stored as digests, can be revoked, and go in POST bodies. A retry with the same verification proof and submission key rotates the tracking code and retains the same reference. Duplicate contact for an active application to the same vacancy yields a neutral receipt without exposing the earlier application. Reuse across vacancies requires an earlier valid access code and the same verified email. Contact matches alone do not authorize profile reuse or merging.

Internal users with `recruitment.opportunities.own` apply as their authenticated employment, without reentering identity data. A candidate may link up to ten verified and current Employee Files versions visible through the existing self-service permission. Links carry the employee, document and version IDs. The source record and file stay in Employee Files. Staff file discovery and pre-employment verification will use source authorization in Phase 11. The My Applications route shows only applications owned by the authenticated company employee. External users can attach an optional resume through the existing private storage and validation hook.

Phase 5 passed eight targeted integration tests and five API tests, including public rate limiting and the existing Identity recovery flow. The DatabaseSetup build, frontend build, feature lint and module registration test passed. The additive `AddCareersApplications` SQL and model snapshot were verified. The tests used isolated SQL Server and a mail stub.

## Phase 6 — Recruitment pipeline and screening

Applications now use their captured pipeline stages for sequential, one-stage-at-a-time movement. Screening questions, criteria and stage targets are snapshotted when an application is submitted, so later vacancy edits affect only future applications. Required answers and screening-stage reviews are validated before advancing. Rejection and withdrawal require active company-specific reasons. Each transition, recruiter assignment and screening review adds append-only activity history. Company-scoped queries and assignment-scoped access protect candidate details; row versions guard writes and each bulk item receives its own result.

Recruitment Pipeline provides an accessible, filterable application list, application details, screening review, reasoned closure, recruiter assignment and vacancy screening configuration. Reapplication is disabled by default and can be enabled in the vacancy screening settings; active duplicate applications remain blocked. The additive `AddPipelineScreening` migration adds application outcome and review fields, immutable activity records, vacancy screening settings, and screening-template JSON validation.

Verification: API build passed; focused screening validation tests passed (3); the Recruitment SQL Server integration test applied all migrations successfully; frontend production build and targeted ESLint passed. EF generated `AddPipelineScreening`, and its idempotent SQL was generated and inspected. Company-scoped repositories and migration mappings were reviewed.

Phase 6 commits: backend `28ea0f5`; frontend `b5849a6`.

## Phase 7 — Interview scheduling and evaluations

Reuse Recruitment application/candidate ownership and the Scheduling module's published employee calendar via a narrow API adapter. Interview schedules use company-local input times converted to UTC, snapshot the selected evaluation scorecard, and check interviewer published work intervals plus overlapping Recruitment interviews. Evaluations are isolated per assigned interviewer and immutable after submission. Interview history is append-only, and evaluation access is limited to authorized readers and assigned interviewers.

Verification: API build passed with no warnings; all six Recruitment unit tests passed; SQL Server migration/repository and navigation integration tests passed (3 total). The SQL Server repository test exercises the interview list, scorecard template, and conflict queries, including an EF translation regression found and fixed during validation. An idempotent migration script was generated and inspected. Frontend production build and targeted ESLint passed.

Phase 7 commits: backend `1f79073`; frontend `335e696`.

## Phase 8 — Assessments and background verification

Assessment assignments are limited to active, consented applications in the `ASSESSMENT` stage. Verification assignments require the `BACKGROUND_VERIFICATION` stage. Both resolve employees and reference types inside the selected company. Configured assessment thresholds determine pass/fail results. Evaluation scores, remarks, verification findings, consent evidence and attachment metadata require separate sensitive grants; attachment downloads are audited. Verification cannot start or complete without recorded candidate consent evidence. Closed records cannot be reopened, and edits use row versions.

Assessment and verification files use the existing private candidate storage adapter while Recruitment owns the metadata and company-scoped access records. The migration adds assessment, verification, attachment, status, score and consent constraints; verification types are seeded idempotently. Dedicated navigation entries and read/manage/sensitive permissions are registered.

Verification: API build passed with no warnings; all three assessment unit tests and three Recruitment/Navigation SQL Server integration tests passed. SQL tests applied the migrations, saved completed outcomes and attachments, and verified company isolation. The idempotent migration SQL was generated and inspected. Frontend production build and targeted ESLint passed.

Phase 8 commits: backend `4acc361`; frontend `cb80fae`.

## Phase 9 — Final selection and hiring authorization

The final-selection workspace compares only active, consented applications immediately before each application's snapshotted `Selected` stage. It brings together screening recommendations, interview evaluations, assessment outcomes and background-verification summaries. Interview, assessment, verification and compensation details are masked unless their respective permissions are present. Recruiter and hiring-manager recommendations and a job-related written justification remain human-authored; the feature does not rank or automatically reject candidates.

Each pipeline can require final-selection approval. The setting is copied onto applications at submission, so later pipeline edits apply only to future applications. Primary selections use the centralized `FINAL_CANDIDATE_SELECTION` approval type, persist a stable submission key before dispatch, and recover incomplete submissions with a background worker. Approval outcomes are company-scoped and idempotent. An approved outcome revalidates the candidate, application, vacancy and remaining approved headcount in a transaction before advancing the application and reserving one slot. If eligibility or capacity changed while approval was pending, the selection is recorded as unavailable rather than overfilling the vacancy. Authorized direct selection remains available when the application snapshot does not require approval. Alternates do not reserve headcount.

Selection records, versioned edits, approval transitions and immutable history are company scoped. Compensation editing is separately authorized, and history responses mask stored compensation for readers without access. Recruitment settings, navigation and permission registration now expose the final-selection approval option and workspace.

Verification: API build passed; it reports two existing `CS9107` warnings in the Organization and Timekeeping DbContexts. All 54 unit tests and six focused Approval, Recruitment and Navigation SQL Server integration tests passed. SQL Server tests applied both additive migrations, verified company isolation, approval outcome replay/idempotency, headcount reservation and application-stage advancement. Idempotent Recruitment and Approvals migration SQL was generated and inspected. Frontend production build and targeted ESLint passed.

Phase 9 commits: backend `88d8e30`; frontend `7fed3ae`.

## Phase 10 — Job offers

Job offers are Recruitment-owned, company-scoped records linked to selected applications. Issuing an offer reserves the vacancy headcount; approval uses the centralized Approvals engine when required. Approved offers can be issued to an external applicant or internal employee, amended with reservation transfer, withdrawn, accepted or declined. One valid rejection closes the approval cycle. Offer deadlines use inclusive company-local dates, and expiry recovery closes the application and releases reserved capacity. External offer links rotate the existing hashed career-access grant and are sent only to its snapshotted verified email; revocation and expiry are respected. Offer responses are idempotent, and sensitive terms remain masked without compensation permission.

The staff workspace supports drafting, approval status and history, issue/amend/withdraw/resend, and printing. External candidates can review and respond through the careers access link; internal applicants respond in My Applications. Offer approval requirements are snapshotted for future submissions. Existing employee and candidate data remain owned by their respective HRIS and Recruitment records; no duplicate identity or document records are created.

Verification: API build passed with zero warnings; all 58 unit tests passed; the focused Recruitment settings/offer and Careers SQL Server integration tests passed (2). Recruitment and Approvals idempotent migration scripts were generated and inspected, including the verified-email snapshot migration. Frontend production build and targeted ESLint passed.

Phase 10 commits: backend `eafc06b`; frontend `3779d0b`.

## Phase 11 — Employee Files in pre-employment

Internal applicants can link verified, current Employee Files document versions to their application without copying document metadata or bytes. During the Pre-employment stage, authorized staff can view linked document metadata and download only the exact employee/document/version references captured by the application. Access requires both Recruitment candidate-read and Organization employee-document-read permission; Organization retains company/scope checks and records content access audit events. The source Employee Files document remains authoritative, and non-pre-employment applications cannot use this endpoint.

Verification: API build passed; the focused Careers SQL Server integration test passed and covers link persistence, access only during Pre-employment, exact linked-version reads, and cross-company query isolation. Frontend production build and targeted ESLint passed.

Phase 11 commits: backend `e78c4f6`; frontend `9ae9102`.

## Phase 12 — External pre-employment document intake

After an external applicant accepts an offer, they can upload scanned, size-limited supporting documents through the existing anonymous careers surface. The request uses the opaque access code in a multipart POST body; only a valid, non-revoked grant for the active application in Pre-employment is accepted, and the candidate's recruitment consent must remain active. Uploads use the shared private storage and malware scan integration, remain Recruitment candidate files, and are not copied into Employee Files. Accepted offers extend the grant by 30 days so applicants can return to onboarding; revoked grants are never reopened. Recruiters review these files through the existing company-scoped candidate workspace.

Verification: API build passed; all 58 unit tests passed; the focused Careers SQL Server integration test passed, covering pre-employment gating, attachment persistence, and normal application access. Frontend production build and targeted ESLint passed.

Phase 12 commits: backend `2ae5142`; frontend `b6cbfa9`.

## Phase 13 — Hiring conversion to HRIS employment

An accepted offer can complete hiring only from the application's snapshotted Pre-employment stage with its vacancy reservation intact. The recruiter selects an eligible employment from the current company's Organization directory, confirms the identity match with a reason, and links the candidate to that exact HRIS employment. Matching never uses candidate email or name. The endpoint requires both Recruitment offer-management and `employees.read` permission. Candidate, application, offer, vacancy counts, audit history, and external access-grant revocation commit in one Recruitment transaction; a retry for the same completed employment is idempotent. Completing the final reserved slot marks the vacancy Filled. Internal applicants are directed to Personnel's movement workflow. Recruitment does not create employee records; if a new employment is needed, it must first be established through Organization.

Candidate Files remain Recruitment-owned in this phase and are not copied into Employee Files. The authorized Employee Files source-reference flow is completed in Phase 14; the Personnel contract draft handoff is completed in Phase 15.

Verification: API build passed with zero warnings; four focused hiring domain tests passed; the Recruitment SQL Server integration test passed; frontend production build and targeted ESLint passed.

## Phase 14 — Recruitment source references in Employee Files

After conversion, the employee's Employee Files workspace can discover the original candidate files as Recruitment-owned source references. The authenticated endpoint returns only files attached to the candidate linked to that company employment after a completed hire, including files retained through an explicitly merged candidate alias. Listing and download require Recruitment candidate-read plus Organization employee-read and Employee Files-read permissions; Organization applies the employee/document scope checks and access audit. Download also records Recruitment access history. File bytes and metadata remain in Recruitment storage; the feature creates no duplicate Employee Files document or version and exposes no write operations.

Verification: API build passed; four focused hiring domain tests and the Recruitment SQL Server integration test passed, including company isolation and merged-candidate source files; frontend production build and targeted ESLint passed.

## Phase 15 — Personnel contract handoff

After a completed hire, users with `personnel.contracts.manage` can continue from the accepted offer into the existing company-scoped Personnel contract form. The handoff pre-fills the already-linked HRIS employment, offer start date, assignment, job title, visible offer terms, and offer-number provenance. It passes those values in router state rather than URL query parameters. Personnel still validates the current employment and assignment, owns contract creation, and controls approval, signature, and activation. No contract is created until an authorized user saves the draft; Recruitment adds no duplicate contract, employee, or document workflow. Internal applicants continue through Personnel movement management.

The handoff binds its company context, rejects malformed or cross-company references, and does not render a draft form while Personnel permission is unresolved or absent. References no longer available from current Personnel options are cleared and called out for correction. The existing Personnel API remains the authorization and validation boundary.

Verification: the Personnel contract UI test covers field prefill, no automatic save, and denial without contract-management permission. Frontend production build and targeted ESLint passed.

## Phase 16 — Applicant communications and candidate data disposal

External applicants receive queued transactional email for application receipt, stage changes and closure, and interview scheduling, rescheduling and cancellation. The worker sends only to external candidates whose current email is verified and whose Recruitment consent remains active; internal employee applicants are excluded. It rechecks current candidate and interview state before sending, suppresses stale schedule notices and withdrawn-consent messages, and retries transient failures. The outbox stores references rather than recipient addresses or rendered messages and uses the existing careers email transport.

Candidate disposal runs hourly only for profiles with an explicitly configured `RetainUntil` date due on the company's local business date. There is no default retention duration. Legal holds, active applications and HRIS-linked hires block disposal. Merged profiles can be configured individually, but their linked profile group is disposed only when every undisposed profile has its own due date; a missing or future date delays the group. Disposal anonymizes profile identity and consent/talent-pool fields, removes notes and candidate/assessment/verification files, revokes external application access, suppresses pending notices, and queues private-storage deletion for retry. It retains structured application and audit history while redacting candidate answers, free-text notes and evaluation details. Candidate selection and offer history preserve structured outcomes while redacting free-text justifications; offer documents are also queued for deletion.

The additive `AddCandidateRetentionAndCommunications` migration adds verification/disposal state, the transactional communication outbox and retryable file-deletion queue. Configure company careers privacy versions and SMTP as in Phase 5; no default retention period or automatic consent is introduced. The focused SQL Server tests cover due-date safeguards, file and history cleanup, verified external notice queueing, idempotent application receipts and exclusion of internal applicants.
