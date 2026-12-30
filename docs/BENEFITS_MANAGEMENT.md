# Benefits Management

## Ownership and boundaries

The existing four-project `Benefits` scaffold is the module boundary. Benefits owns company-scoped
benefit categories, benefit types, providers, plan drafts and published revisions, eligibility rules
and exemptions, statutory membership verification metadata, benefit enrollments and dependent
coverage, entitlement grants and the append-only utilization ledger, benefit requests and claims,
settlement references, renewal review queues, and payroll handoff records.

Organization remains the single source of truth for employees, employments, employment types,
employment statuses, regularization dates, movement effective dates, dependents and family
relationships (`EmployeeFamilyMember`), and government identification records
(`EmployeeGovernmentIdentification`). Benefits references those records by ID and snapshots only the
values needed for historical coverage and dependent records. It never creates a second employee,
dependent, government ID, or document store.

Identity provides the selected company, employment-scoped grants, and the signed-in employment ID.
Approvals owns approval workflows, requests, and decisions. Employee Files owns private document
storage, versions, checksums, verification, and authorized document access. Performance owns
evaluations and released recommendations. Onboarding and Offboarding own their checklists and
separation records. Personnel Management owns contracts, movements, and effective-dated employment
history. Notifications remains a scaffold without a delivery service; Benefits exposes in-app
assignments, approvals, deadlines, renewal and expiration indicators in its own workspaces.

Leave Management keeps all leave policies, balances, and statutory leave entitlements. Payroll,
Timekeeping, Loans, Expenses, Statutory, and Accounting remain separate future integrations. This
module does not calculate SSS, PhilHealth, or Pag-IBIG contributions, taxes, statutory deductions,
13th month pay, retirement pay, or loan amortization, and it does not process payroll or actual
financial payments.

## Authoritative records and rules

- **Eligibility** is evaluated deterministically from the selected company, current Organization
  employment snapshot, plan effective dates, configurable criteria, waiting periods, and authorized
  individual exceptions. Every result includes explanation codes and text.
- **Enrollment** always links to an employee employment and a published plan revision. The published
  revision is frozen; enrollment snapshots preserve employment context, plan revision identifiers,
  and contribution arrangements. Active overlapping coverage for the same plan is rejected. Overlap
  in the same category is rejected unless the plan allows concurrent coverage.
- **Dependents** are selected from the employee's existing Organization family members. Coverage
  snapshots the dependent's name, relationship, and birth date and validates plan-specific
  relationship, count, and coverage rules.
- **Entitlements** are company-administered balances with currency or quantity units and explicit
  period, proration, carryover, and expiration configuration. Balances are calculated on the backend
  from append-only ledger entries. External HMO/provider coverage limits are never represented as
  authoritative utilization without verified provider data.
- **Requests and claims** separate approval status, utilization status, and settlement status.
  Approval never marks a claim as paid. Centralized Approvals is used for plans that require approval.
- **Payroll handoff** records are immutable, versioned, and idempotent. If Payroll is unavailable,
  authorized pending handoff records and a simple CSV export are exposed. Nothing is auto-settled.

## Phase ledger

Entitlement ledgers apply to company-administered plans. Monthly, quarterly, semiannual and annual periods use calendar boundaries. A one-time period can use a custom date range. A capped carryover can have its own expiry. Balances use the open period and earlier periods remain available in history. Reservation, utilization, release and reversal operations use company-scoped idempotency keys and serializable SQL transactions.

| Phase | Changes |
| --- | --- |
| 0 | Inspected the existing Benefits scaffold (empty four-project scaffold with no entities, DbContext, or controllers), Organization employee/profile/dependent/government ID records, Identity scoped grants, Approvals consumer contracts, Personnel management, Employee 201/Files document storage, Recruitment offer benefits summary, Onboarding/Offboarding contracts, Performance conventions, and Notifications scaffold. Verified clean `dev` checkouts at backend `d074d1b` and frontend `85a6c1c`. Baseline backend Release build succeeded; frontend baseline ran 173 tests (157 passed, 16 pre-existing failures). |
| 1 | Added company-scoped Benefit catalog in `benefits` schema: 11 default categories, 6 benefit types with administration methods, providers, plans with Draft/Published/Inactive lifecycle, and immutable published revisions that freeze the definition and category/type/provider name snapshots. Added validation for coverage amounts/percentages, contribution rules, effective dates, dependent limits, codes, and contacts; row-version concurrency; audit logs; starter provider and draft HMO plan seeding; `BenefitsDbContext` migration `AddBenefitCatalog`; permissions `benefits.plans.read/manage` and `benefits.providers.read/manage`; Navigation entries for Benefit Plans and Benefit Providers; DatabaseSetup migration/seeding wiring. Added domain, SQL Server integration and API/RBAC/isolation tests. |
| 2 | Added configurable plan eligibility rules (departments, positions, employment types, employment statuses, minimum tenure, regularization, waiting period) validated against Organization references, deterministic eligibility evaluation with explanatory reasons and coverage dates, plan eligibility preview, employee/published-plan discovery, audited individual Allow/Deny exceptions with effective dates and row versions, and self-service eligibility/membership endpoints. Added metadata-only statutory membership records for SSS, PhilHealth, Pag-IBIG and ECC linking to existing Organization government IDs with masked outputs by default, sensitive reveal permission, verification metadata, duplicate prevention, migration `AddBenefitEligibilityAndMemberships`, permissions `benefits.employees.read/manage`, `benefits.memberships.read/manage`, `benefits.sensitive.read`, `benefits.self.own`, Navigation Employee Benefits entry, and API/integration/domain tests. Frontend: extended Benefit Plans editor with eligibility criteria configuration and added eligibility preview and audited exceptions dialogs; added Employee Benefits workspace with employee eligibility discovery, statutory membership list/create/edit and masked government ID reveal. |
| 3 | Added employee benefit enrollments linked to employment and frozen published plan revisions with snapshot category/type/administration/provider terms, individual and bulk enrollment with per-employee failure reporting, eligibility/waiting-period/company/coverage-date/duplicate-overlap validation, provider reference and premium arrangement recording, statuses Pending/Active/Suspended/Expired/Terminated/Cancelled with guarded transitions and append-only history, and Organization dependent snapshots with limits, additional premiums, document-required verification metadata. Added `BenefitEnrollmentService`, `BenefitEnrollmentsController`, repository/DI wiring, migration `AddBenefitEnrollments`, permissions `benefits.enrollments.read/manage`, API RBAC/isolation tests and domain lifecycle tests. Frontend: added Benefit enrollments workspace to Employee Benefits with new/bulk enrollment dialogs, plan revision and premium arrangement selection, Organization dependent coverage selection, enrollment detail editing, dependent verification and document metadata, status transitions and history. |
| 4 | Added enrollment-linked entitlements and append-only ledger in `AddBenefitEntitlements`. Employee Benefits displays available, reserved and utilized balances, grant and expiration history, and authorized entitlement creation and adjustments. Claims and approval integration follow in Phase 5. |
| 5 | Added Benefit Requests and company-scoped request history. Published plan rules control evidence requirements, active coverage, entitlement linkage and submission deadlines. Registered Benefit Request in Centralized Approvals and connected outcomes and recovery. Claims reserve against the open entitlement period at submission and validate the occurrence against coverage and entitlement dates. Partial direct approvals record a reason and release the unused reservation. Settlement confirmation uses a separate finance permission. Employee Files remains the source for evidence versions. |
| 6 | Added My Benefits under Employee Self-Service. Authenticated employment scope supplies all employee identifiers. Employees can see eligibility, coverage history, dependents, balances, masked statutory verification, claim approval and settlement status, and expiration indicators. Draft submission and withdrawal reuse the Benefits request lifecycle and existing Employee Files permissions. |
| 7 | Added coverage and renewal review, with configurable renewal cadence and continuation on published plans. HR can review changed eligibility, separation, enrollment candidates and statutory follow-up, and start renewal using the current published revision. Existing Recruitment offers, Onboarding cases, Personnel history, Offboarding cases and authorized finalized Performance results provide lifecycle context. Review and status commands record audit history and support replay. Activation on approval-required plans checks for an approved enrollment request for the same revision and coverage date. |
| 8 | Added Benefits Overview, Employee 201 Benefits history and printable coverage and utilization summaries. Utilization groups by the historical enrollment category, current Organization department, transaction month, and currency or quantity. The finance workspace prepares versioned immutable source snapshots for grant periods, premium arrangements, authorized employee deductions and approved reimbursements. Pending exports exclude confirmed claims and changed or inactive premium sources. |
| 9 | Hardened Benefits security, data controls and final verification. Plan configuration now supports non-monetary and membership-tracking administration methods, percentage-of-premium contributions, optional concurrent coverage by category, and restricted dependent relationships; coverage-amount validation follows the selected administration method. Enrollment dependents store optional coverage dates and coverage limits validated against relationship, enrollment dates and plan limits; enrollment and dependent writes run in company transactions, overlapping coverage respects concurrent-coverage configuration, enrollment creation supports operation idempotency, and dependent details/history reasons require `benefits.sensitive.read`. Statutory membership responses always mask numbers and hide linked government ID identifiers and sensitive metadata unless the user holds `benefits.sensitive.read`; explicit reveal uses `POST /api/benefits/memberships/{id}/reveal` and writes a `GovernmentIdentificationRevealed` audit entry without the number. Allow exceptions compute eligibility from the latest of exception start, employment start and plan start, then add waiting period. Requests not linked to enrollment must use the current published revision and check earliest coverage date. Entitlement expiry caps expirations against total available balance. Payroll employee deductions accept percentage-of-premium contributions. Added migration `AddBenefitCoverageControls`, expanded seeded categories/types (11 categories, 8 types), and updated frontend plan/membership controls with gated reveal. |
| 10 | Completed dependent coverage UI in the existing enrollment workspace. New enrollments and dependent add/edit forms collect per-dependent coverage start date, end date and coverage limit; options filter plan-allowed relationships and inputs validate enrollment boundaries, plan dependent limits and plan coverage limits before submission. Enrollment details, dependent rows, enrollment history and My Benefits coverage details display dependent coverage dates and limits. Enrollment history details from dependent add/update now include effective coverage dates and limit. Sensitive dependent details, add/edit forms and dependent lookups require `benefits.sensitive.read`, while status actions preserve stable operation IDs for idempotent replay. |

| Phase | Backend commits | Frontend commit | Verification |
| --- | --- | --- | --- |
| 0 | `8d377cb` | | Baseline recorded above. |
| 1 | `ca82675` | `89d8428` | Catalog covered by the current Benefits API and integration suites. |
| 2 | `8024f8c`, `f75af8b`, `5fb298b` | `4faad41` | Eligibility covered by the current Benefits API, integration and UI suites. |
| 3 | `35c9577`, `dd31723` | `bb6b7f1` | Enrollment covered by the current Benefits API, integration and UI suites. |
| 4 | `63366e9a2490729b649d9d54854381761d231271` | `df6f65a0605649eae7dec665bcdd2b3552f214ea` | Backend Release build, 11 integration tests, 4 API tests, frontend build and scoped lint, and 7 targeted frontend tests passed. The full frontend suite passed all 180 tests with two workers. EF reported no pending model changes. Two reference-only DatabaseSetup runs against a new SQL Server LocalDB database applied all four Benefits migrations and left one starter plan in the default company. |
| 5 | `3fe985f64f3dba34d990279781a53a7d0776d1a7` | `367db7b69a20fdd9bae05e279dbfd224deade56e` | 5 unit, 26 integration, 13 API and 2 architecture tests passed with the Benefits and Approvals filter. Frontend build, scoped lint and 48 targeted tests passed. Both EF snapshots matched their current models. |
| 6 | `bb0ff0b02ef1a20e929bbfb3390b882e14908e22` | `384990c9653ff8d14cb7d281cb76e171b8c00d72` | 11 integration tests and 5 API tests passed, including own-scope drafts, withdrawal, and settlement denial. Frontend build, scoped lint and 49 targeted tests passed. |
| 7 | `c989d3e6e403732d7be90a0d536ff60fb9670a48` | `adcfded31114ad569eece477de36ba23c605faf9` | 11 integration tests, 5 API tests, frontend build and scoped lint, and 49 targeted frontend tests passed. EF reported no pending Benefits model changes. |
| 8 | `181722c` | `78463b0` | 5 unit, 26 integration, 13 API, and 55 targeted frontend tests passed. The handoff API test verifies idempotent export and removal from pending export after confirmed settlement. |
| 9 | `f6adf3bad9e1e95f31f130f66dc4595a10995615` | `2eaeb7fa1db0116bd2e96735f3d9abdaacb94056` | Backend Release build succeeded; all 274 tests passed (62 unit, 2 architecture, 121 integration, 89 API), including RBAC, company isolation, sensitive masking/reveal audit, concurrency, dependency coverage, eligibility and navigation checks. EF reported no pending model changes for `BenefitsDbContext`. Two `--reference-only` DatabaseSetup runs against a fresh disposable LocalDB database applied all 7 Benefits migrations including `AddBenefitCoverageControls`, kept one company, 11 categories, 8 types, one provider, one starter plan and 94 navigation items, then the database was dropped. Frontend lint was clean, production build succeeded (chunk-size warning only), and all 183 tests in 33 files passed with two workers. |
| 10 | `9144eed94965b650552d0745027c5a8a4380d1fe` | `2603a6cd33b3728a257d9b0f989c5a07feb85979` | Backend Release build succeeded and all 5 filtered Benefits API tests passed, including dependent coverage validation, persistence, update and history details. Frontend lint was clean, production build succeeded (chunk-size warning only), the 12 targeted Benefits tests passed and the full suite passed all 185 tests in 33 files with two workers. No schema migration was required. |
