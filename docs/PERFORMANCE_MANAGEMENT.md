# Performance Management

## Ownership and access

The existing four-project Performance scaffold is the module boundary. Performance owns templates, rating scales, periods, assignments, goals, assessment versions, scoring records, release and acknowledgment history, and improvement plans. Organization owns employment, company, department, position, employment type, and the direct reporting relationship. Resolve eligibility and the direct supervisor through Organization in the selected company. Use the current company business date and the Organization access-eligible employment status, start date, and separation date. Confirm eligibility of an alternate reviewer and record the HR actor and reassignment reason.

Identity provides the selected company, scoped grants, and signed-in employment ID. Self-service queries must include that employment ID. Reviewer operations must require a matching assigned reviewer and the corresponding permission. Reject self-review even if the same shared person is found through another employment. HR-wide operations require a company-wide grant. Separate employee, supervisor, and HR views before serialization so unreleased ratings, supervisor drafts, and confidential notes remain restricted.

Employee Files and Employee 201 already read the Organization employment record and its authorized documents. Retain source IDs and resolve access through the owning module on each view. Reuse private document storage. Personnel owns employment contracts and movement actions. Performance can provide a reference to a released result or recommendation. Onboarding can supply probationary context. Offboarding can supply separation context for an authorized evaluation disposition. The Notifications scaffold has no delivery service, so provide assignments, due dates, and status changes in the existing workspaces.

## Revisions and scoring

Publishing freezes ordered categories, criteria, weights, and the rating scale definition. Assignments snapshot the published revision and the relevant employment and reviewer context. Record business dates in the company time zone and audit events in UTC. Use SQL Server row versions and company-scoped uniqueness for mutable records. Keep one assignment per employment and period by default.

Use decimal arithmetic on the backend. Category weights sum to 100, and criterion weights sum to 100 within each category. Each applicable criterion contributes its rating multiplied by its criterion weight and its category weight. An authorized exclusion requires a reason and redistributes weight among applicable criteria in the same category. An empty category or a missing applicable rating prevents scoring. Round display values and the rating used for classification to two decimal places with midpoint rounding away from zero. Select the highest configured threshold at or below that rating. Preserve inputs, results, and any separately authorized adjustment. Keep self-assessment, supervisor, and final scores independent. KPI measurement contributes through its linked criterion so the same goal weight cannot count twice.

## Release and integrations

Keep final review, approval, release, and acknowledgment as distinct transitions. Where approval is required, persist the submission intent and a unique cycle key before calling Centralized Approvals. Use its registered consumer, delivery receipts, and recovery pattern. Acknowledgment records receipt and any employee comment. A finalized correction starts a new version and goes through the configured approval policy again. Evaluations and improvement plans preserve history after separation and do not initiate employment changes.

## Phase ledger

| Phase | Changes |
| --- | --- |
| 0 | Backend `aaf3ffb`. Inspected the existing scaffold and relevant HRIS contracts. Both initial checkouts matched remote `dev`. Solution build and 40 frontend router tests passed. |
| 1 | Backend `8be2147`, frontend `365c23d`. Added template, type, and scale configuration and the additive Performance schema. Eight integration tests, five Navigation API tests, the EF model check, and frontend build, lint, and 40 router tests passed. |
| 2 | Backend `9a71a9a`, frontend `ca45593`. Added periods, employment assignments, reviewer selection, audit history, and workspaces. Nine integration tests, five Navigation API tests, the EF model check, and frontend build, lint, and 40 router tests passed. |
| 3 | Backend `d007b04`, frontend `e6ea1ee`. Added goals, KPI measurement and evidence references, the Goals and KPIs tab, and employment-scoped goal actions in My Performance. Nine integration tests, five Navigation API tests, the EF model check, and frontend build, lint, and 40 router tests passed. |
| 4 | Backend `4ebb4d6`, frontend `98ac9db`. Added employee self-assessment drafts, confidential reviewer access, versioned submission and return. Three targeted integration tests, five API tests, the EF model check, frontend build, lint, and 40 router tests passed. |
| 5 | Backend `1494110`, frontend `489d585`. Added the supervisor queue, independent ratings, deterministic scoring, and audited return and resubmission. Four targeted integration tests, five API tests, the EF model check, frontend build, lint, and 40 router tests passed. |
| 6 | Backend `707b089`, frontend `f5642d6`. Added final review, durable Centralized Approvals cycles, versioned release and amendment, acknowledgment, and completion. Seven targeted integration tests, five Approvals API tests, both EF model checks, frontend build, lint, and 40 router tests passed. |
| 7 | Backend `719544c`, frontend `2e43720`. Added scoped improvement plans, objectives, progress reviews, extensions, acknowledgment, and closure. Ten targeted integration tests, five Navigation API tests, the EF model check, frontend build, lint, and 40 router tests passed. |
| 8 | Backend `6897c22`, frontend `a45bebe`. Added the overview, rating cohort privacy, Employee 201 history, authorized source references, movement handoff, and print summaries. Eleven targeted integration tests, five Navigation API tests, the EF model check, frontend build, lint, and 45 frontend tests passed. |
| 9 | Security and final verification. Fixed `TokenAccess` to preserve `Own` and `Team`-scoped Performance permission claims for `[Authorize]` policies, added `PerformanceApiTests` for HTTP RBAC and single-company isolation, and fixed `employee-movements.test.tsx` router context after the Phase 8 movement handoff. EF model checks and two-pass isolated LocalDB `DatabaseSetup` idempotency passed. Full frontend lint, build, and 173 tests passed; backend Unit (62/62), Architecture (2/2), Integration (109/110; `CareersSqlServerTests` passed 1/1 individually), and API (82/84; 2 pre-existing UTC-vs-local-midnight date assertions in Personnel/Contracts) passed. |

## Templates and rating scales

Open **Performance Management → Evaluation Templates** in a single company. Organization-scoped `performance.templates.read` exposes templates, rating scales, types, and revision history. Organization-scoped `performance.templates.manage` authorizes configuration changes. Applicability uses active Organization department, position, and employment type references, including validation of the department-position pairing.

Drafts can be saved while weights are being configured. Publishing requires category weights of 100% in total and criteria weights of 100% in each category. Rating levels and classification thresholds use two decimal places. Thresholds are unique, confined to the rating range, and start at the lowest rating. Supervisors are required for assigned evaluations under the planned lifecycle. Templates configure self-assessment and final review.

The additive `AddPerformanceTemplates` migration creates the `performance` schema and its migration history. Types, scales, and templates use company-scoped stable codes. Published revisions freeze the ordered definition and the selected rating scale in a single transaction. Draft changes and deactivation preserve all published revisions. DatabaseSetup adds six evaluation types, a five-point scale, and starter drafts for Annual Evaluation, Probationary Review, and Quarterly Check-In. Reruns preserve saved edits.

## Evaluation periods and assignments

An evaluation period selects a published template revision and can narrow its company eligibility by department, position, and employment type. Coverage dates are inclusive. Goal setting starts within the coverage range. The self-assessment deadline falls on or after coverage ends, followed by the supervisor and final review deadlines. Draft periods can be configured, open periods accept assignments through the goal-setting deadline, and periods in review accept deadline extensions. Cancellation and deadline extensions require a recorded reason.

An eligible employment must be active on the company business date and overlap the coverage period. The selected employee's current direct supervisor must be an eligible employment in the same company. The same employee or shared person cannot review their own evaluation. HR can reassign the reviewer to a different eligible employment and must record the reason.

An assignment preserves its employment context and the immutable template revision. A standard assignment is unique per company, period, and employment. HR can deliberately create a distinct evaluation with a new request key and a documented reason. Retrying the same assignment returns the existing IDs. The additive `AddPerformancePeriodsAndAssignments` migration adds company-keyed periods, assignments, and lifecycle events. Row versions guard changes to periods and individual evaluations.

## Goals and KPIs

One live goal can link to each KPI criterion in the frozen template. The goal gets the category weight multiplied by the criterion's share within that category. Competencies do not receive separate goal weight. Goal proposals and agreements are available through the goal-setting deadline. Employees and assigned supervisors can agree each other's proposals. HR may record an agreement or amend an agreed target with an audited reason. Amendments preserve the prior and new target in lifecycle history.

For numeric, percentage, and milestone goals, attainment is `(actual - baseline) / (target - baseline) × 100`, clamped to 0–100 and rounded to two decimals. The same signed formula works in both improvement directions. Whether a target is achieved uses the exact measurement comparison. Percentages are bounded at 0–100. Milestones use 0 and 1. Qualitative goals record a verified outcome and supporting remarks. Missing actuals have no attainment. Goal attainment remains independent of the evaluation rating.

The Goals and KPIs workspace is available in Employee Evaluations and in My Performance for the selected employment. Organization-scoped evaluation read grants can see company assignments. Team-scoped evaluation read grants are restricted to assignments where the signed-in employment is the reviewer. My Performance requires `performance.self.own` and always filters to the signed-in employment. Evidence references use authorized version IDs from Employee Files. The source owns file access and storage. The additive `AddPerformanceGoals` migration adds goals, frozen KPI weights, row versions, and goal audit references.

## Self-assessment

The employee's self-assessment has an editable draft or returned version and append-only submissions. Submitting validates the company business deadline, accomplishments, required remarks, criterion identities, and ratings against the frozen scale. Templates that require self-assessment require each criterion to be rated. The submission freezes responses, authorized document version references, and reported goal progress and moves the evaluation to supervisor review.

The assigned reviewer and authorized HR can see submitted versions and return the current submission with a reason. Returned assessments retain the prior submission and can be corrected and resubmitted within the configured deadline. Reviewers do not receive the employee's saved draft. Employee endpoints only return their own self-assessment and its version history. `AddPerformanceSelfAssessments` adds the assessment records, version history, and evaluation concurrency counter.

## Supervisor reviews

The assigned reviewer can use **My review queue** in Employee Evaluations. Submission requires the required self-assessment and verified outcomes for agreed KPI goals. For an optional self-assessment, the supervisor can submit after the employee submits or the self-assessment window ends. Organization resolves the current reviewer employment eligibility and shared-person check. The draft belongs to that reviewer assignment. Reassignment retains the former draft and starts a separate draft for the new reviewer.

The backend calculates the supervisor rating from the immutable revision and stores the inputs, classification, criterion contributions, category contributions, and verified goal progress on submission. Assigned reviewers can explicitly exclude a criterion with a reason. Its weight redistributes within the same category. Missing ratings and entirely excluded categories prevent scoring. The submitted employee rating is calculated separately when its responses contain every rating. An authorized HR manager other than the employee and supervisor can return a supervisor submission with a reason. Resubmission appends a new snapshot.

`AddPerformanceSupervisorReviews` adds reviewer-specific drafts, immutable submissions, and a reviewer assignment revision. Employee self-service has no supervisor draft or submitted-review endpoint.

## Final review and release

The company-scoped `performance.final.manage` permission authorizes final review. The employee and assigned supervisor cannot perform that review for the same assignment. HR can verify the stored supervisor score and may adjust it within the frozen scale with a reason. The final result preserves both values and the applicable classification. Final review comments are required by templates that opt into formal final review.

Templates can require the `PERFORMANCE_EVALUATION` Centralized Approvals application type. Configure an applicable company workflow with self-approval disabled at every level. The Performance module saves the immutable final version and its submission key before contacting Approvals. Missing or rejected workflows return the version without authorizing release. Temporary failures are retried, accepted requests remain linked, and outcome replay is idempotent. HR can request return from approval and submit a new version. `RegisterPerformanceEvaluation` seeds the application type and `AddPerformanceFinalResults` adds result versions and approval receipts.

Only a finalized version can be released. The selected employee can read released versions and record acknowledgment, optional comments, and disagreement. HR completes the acknowledged current version. Corrections require an amendment reason and create a new final version with the original approval requirement. Previously released versions and acknowledgments remain available.

## Improvement plans

`performance.plans.read` and `performance.plans.manage` use company-wide Organization scope for HR or Team scope for the assigned supervisor. A supervisor can initiate a plan for a direct report. HR can choose another eligible supervisor. Only plans activated for the signed-in company employment appear in My Performance. A plan can reference a finalized evaluation for the same employment. Supervisor lookup is limited to released evaluations.

Drafts capture concerns, measurable objectives, support, development recommendations, and review dates. Activation publishes the plan to the employee. Progress and formal reviews append history. An extension preserves prior review dates, records the prior target, and opens a new acknowledgment. Completion requires a formal review, documented remarks, and a recorded outcome. Cancelling preserves the plan and its audit history. `AddImprovementPlans` creates company-owned plans and progress events and enforces creation-key uniqueness and row-version concurrency.

## Overview and linked workflows

The company Overview requires Organization-scoped `performance.overview.read`. Period and department filters apply to evaluation counts and ratings. The active period and improvement plan counts reflect the company. Rating cohorts use each evaluation's latest released version and group by period, department snapshot, and identical rating scale definition. Cohorts with fewer than five distinct employments are withheld, and the distribution is withheld if any classification group is below that threshold. Individual ratings use their own authorized workspaces.

- **Organization and Onboarding.** Assignment candidates can be filtered by the Organization probationary employment type. Users with Onboarding read permission see recorded onboarding status. This context does not affect eligibility.
- **Personnel.** The Employee 201 Performance tab exposes scoped released history and probationary, promotion, or regularization recommendation references. An authorized movement manager can prefill the employment and performance reference in the existing movement form, then save a draft through Personnel.
- **Offboarding.** The employee's offboarding workspace links to pending evaluations. Authorized HR can record a disposition against the owning separation record or use the evaluation's authorized cancellation or completion actions. Separation can progress independently.
- **Employee Relations.** An evaluation can reference a case for the same employment only if the caller can read confidential case data in that company. The case reference is resolved again on each view and is excluded from general evaluation history. Incidents and cases never change scores.
- **Leave and Scheduling.** Permission-gated links open existing administration workspaces as context. Performance scoring uses the published rubric and verified goals.
- **Employee 201 and Employee Files.** Organization-scoped `performance.history.read` adds released results and activated plan references to Employee 201. Goal and self-assessment evidence uses Employee Files version references and source access checks. Finalized results and plans have printable summaries.
- **Notifications.** Assignment queues, deadlines, return reasons, overdue flags, and released results are visible in the app. The shared Notifications scaffold has no delivery service.

`AddRestrictedPerformanceSource` adds the optional case reference to evaluations. Payroll, full Timekeeping, and Learning and Development remain separate future integrations.
