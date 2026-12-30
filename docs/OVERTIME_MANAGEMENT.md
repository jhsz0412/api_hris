# Overtime Management

## Phase 0 · Ownership and contracts

The solution already contains four Overtime projects and the frontend feature registry contains an empty Overtime module. Centralized Approvals already recognizes `OVERTIME`. Extend these entry points and give Overtime its own schema for policies, requests, verification history, and compensation dispositions.

| Source | Integration |
| --- | --- |
| Identity and Organization | Resolve the selected company and action-specific employee scope using Identity and Organization contracts. Resolve employment and assignment as of the target work date. Store company and employment references on the request for history across transfers. |
| Scheduling | Read `IEmployeeScheduleCalendar.ReadPublishedAsync` and preserve schedule and calendar revision references. Inspect the preceding shift for overnight overlap. The published reader reports an unpublished day as `Missing`, including when a holiday exists on that date. Resolve that holiday through Scheduling and require explicit review for missing shifts. |
| Leave | Leave owns both application conflicts and the balance ledger. The schedule change contract reports conflict dates. Overtime needs an interval-level reader that respects Leave's recorded covered intervals. CTO needs a Leave-owned credit and reversal contract with source idempotency, supported units and expiration, and reconciliation when credits have been consumed. |
| Approvals | Reuse `IApprovalConsumerService`, a persisted submission intent, and the stable `ApprovalOutcomeV1` event ID. Apply outcomes with an idempotency receipt and keep requested and approved intervals separate. |
| Employee Files | Authorize the employment and use `EmployeeDocumentService` to resolve private document and version references. Reuse file access and audit checks for downloads. |
| Timekeeping Foundation | Reuse company-scoped raw punch records and Organization's biometric mapping as optional evidence. Verification remains a separate auditable Overtime decision. Define a future input for verified intervals keyed by attendance source and correction version. |
| Future Payroll | Publish versioned handoffs from verified eligible minutes with immutable Overtime source identifiers. Keep preparation, handoff, confirmed settlement, and reversal as separate states. |

Use integer minutes and offset-aware interval timestamps. Preserve the local target work date independently of calendar segments. Compute duration once on the server and keep requested, approved, verified, and compensated minutes separate. Use a transactional write boundary for request conflicts and durable operation keys for retries. Keep CTO disabled in starter configuration.

## Phase ledger

| Phase | Status |
| --- | --- |
| 0 · Architecture and baseline | API inspection `e039a9bca8e352675b1f53209fd4121c3d0eb891`. Frontend test stabilization `cc9f5e61504ea78445733ffd4b25141552be453f`. Backend baseline passed all 274 tests. Frontend baseline passed all 185 tests after preloading the affected route modules in tests. |
| 1 · Policies | API `d1c81236950338eeb43afb1a4f3829d8d9873dcc`, frontend `3fbe3e0479cb89e2cbecc2baaf804909ae5cb023`. Release build and 24 targeted backend tests passed. Frontend build, lint, and three targeted tests passed. EF reports no pending changes after `AddOvertimePolicies`. Two isolated DatabaseSetup runs kept one starter template. |
| 2 · Filing | API `a36dfa1d37649af5cba39d62630def62c72230ea`, frontend `d5c4043c0ea50868615994ccfc4bc62163fab779`. Release build, 24 targeted backend tests, and the focused Overtime SQL rerun passed. Frontend build, lint, and four targeted tests passed. EF reports no pending changes after `AddOvertimeRequests`. |
| 3 · Approvals | API `a5fa73ccc6536285a9c2d0acf204f3c09da544ba`, frontend `a47d4a779e863691ba69f33e540aea8f0977b86b`. Thirty targeted backend tests and seven targeted frontend tests passed. Frontend build and lint passed. EF reports no pending changes after `AddOvertimeApprovals`. |
| 4 · Verification | API `b57f86b2c69aaeb654970516246eb0cd54372abd`, frontend `3b606fd979ca94953c20b7325601bad8b85a8f5c`. Twenty-six targeted backend tests and four targeted frontend tests passed. Frontend build and lint passed. EF reports no pending changes after `AddOvertimeVerification`. |
| 5 · Compensation | API `e765d0492eb94819e1cbc327ba2f6a82fa42b848`, frontend `89a9efb475059ead7a17ea914259baa616bd1465`. Nineteen targeted backend and eleven targeted frontend tests passed. Frontend build and lint passed. Leave and Overtime EF models match their migrations. |
| 6 · Self-service | API `e5ac4e906e5f75a0c107e92fb9fa48eb9a2c6aa1`, frontend `7b021ca7485fe860519dd224036333b732ad4b85`. Forty-six targeted backend tests and 44 targeted frontend tests passed. Frontend build and lint passed. |
| 7 · Overview and history | API `a6b9b224eb35c447e3694a0963a3a32863af3ed6`, frontend `67fad86bbef31314417b1b40a52dec5ef09b8d4e`. Overtime Overview aggregation, filters, verification queue views, employee request filtering, and Employee 201/Offboarding history were added with permission and navigation registration. Full backend suite passed all 280 tests (2 architecture, 62 unit, 127 integration, 89 API), including 6 focused Overtime SQL/unit tests; the increased Identity permission assignment limit was verified by the full API suite. Frontend lint and production build passed, targeted tests passed all 17 tests, and the full suite passed all 196 tests in 36 files. EF reports no pending Overtime model changes. |
| 8 · Security verification | API `b0042c8a850b148db7d9f915bd342cbabd62bc52`, frontend unchanged `67fad86bbef31314417b1b40a52dec5ef09b8d4e`. Added HTTP security tests covering anonymous 401 responses, permission separation, company selection and cross-company denial, cross-employee 404s, and successful overview/history access. Release build passed with 0 warnings and 0 errors. Backend suite passed architecture 2/2, unit 62/62, and API 90/90; integration passed 126/127 with only the intermittent `CareersSqlServerTests` `SentAtUtc` failure, which passed 1/1 when rerun alone. Isolated two-pass `DatabaseSetup --reference-only` against a disposable LocalDB database confirmed five Overtime migrations and one starter policy revision for the seeded company, then the disposable database was dropped. Frontend lint, production build, and all 196 tests in 36 files passed. |

## Policy revisions

Overtime Policies publishes a complete policy for one company and local effective date. The current policy for a work date is the latest publication effective on or before that date. Published revisions are immutable, and retrying a publication with the same operation ID and content returns the same revision. DatabaseSetup seeds an unpublished template without operational duration limits or compensation settings.

Policy publication requires company-level `overtime.policies.manage`. Reading and navigating to policies requires `overtime.policies.read`. Optional CTO settings require an active, balance-tracked Leave type and a verified authorization reference from the company. The reference records the company's validation of the applicable rules. Actual verification remains mandatory for any compensation.

## Filing and validation

Overtime Requests supports scoped filing, schedule previews, editable drafts, submission, and withdrawal. The backend uses the target work-date policy, effective employment assignment and status, published shift revisions, and the Scheduling holiday calendar. Leave supplies pending and approved covered intervals. For legacy Leave records without intervals, use covered dates conservatively. Employee Files owns attachments and authorizes document version selection.

The application accepts up to 24 hours across at most two local calendar dates. An after-midnight interval can use the previous work date when an overnight shift ends on the start date. Net requested minutes are rounded once and apportioned by elapsed time across calendar segments so segment totals match the request. Weekly limits use Monday through Sunday. Missing schedules, filing windows, work classifications, and allowed policy limits can be overridden only with the scoped exception permission and a recorded reason. Employment ownership, regular shift conflicts, active overtime overlaps, leave conflicts, and evidence authorization remain mandatory validations.

## Approvals

Publish an `OVERTIME` workflow in Centralized Approvals for policies that require approval. Disable self-approval at every workflow level. The Overtime submission is persisted before routing, and background recovery retries using a stable approval cycle key. The Centralized Approvals inbox handles decisions. The Overtime workspace tracks the result and supports an independently authorized reviewer returning or cancelling a request with a reason and proposing a smaller approval interval under an eligible policy.

The source completes a return, cancellation, or withdrawal after the pending centralized cycle closes. Retried outcomes are applied once. Published policies that allow authorization without centralized approval are evaluated by the same processor. Approved intervals and minutes are stored independently of requested values. Compensation still requires verified actual overtime.

## Actual verification

The Overtime Verification queue compares authorized intervals with manually recorded actual work. Actual elapsed minutes deduct the recorded unpaid break. Optional read-only evidence uses existing Timekeeping access, source references, and employee mappings. Use Employee Files for document evidence.

Excess or unapproved work is preserved as Requires review with its full interval and minutes. An independent reviewer can verify that work after reviewing the applicable policy, evidence, schedule, and conflicts. Reopening appends a correction revision and preserves the original measurement, remarks, and verification history. The Timekeeping application boundary accepts source and correction identifiers for future producers.

## Compensation disposition

An authorized officer chooses one disposition for the latest verified minutes in Overtime Verification. The Payroll JSON export includes the immutable verification and policy references, employment, company, effective work date, and verified calendar segments. Finance records handoff and settlement independently using confirmed references. Reversing a delivered or settled handoff requires a confirmed external reversal reference and Payroll permissions.

CTO requires enabled conversion rules on the snapshotted company policy, a verified authorization reference on the disposition, and a covered Leave period. The full conversion must fit the policy maximum. Conversion rounds down to the Leave ledger's hundredth-of-a-day unit. Credits expire on the earlier of their policy date and the Leave period end, with both posting and closure idempotent by overtime source. Leave holds new reservations that could use an overdue unclosed credit. If an account already has usage, reservations, or an insufficient balance, an authorized officer reconciles the unused days and records a reference. This preserves consumed balances and prevents duplicate compensation. A completed disposition must be safely reversed before the same verified minutes can be assigned again.

## Employee self-service

Grant `overtime.self.own` with Own scope and link the user's account to an employment in the selected company. My Overtime uses the same filing, preview, evidence, approval, and withdrawal logic as the administration workspace. Its separate API scope accepts only the linked employment, even for a user who also has departmental or company permissions. The activity view shows recent actual hours and compensation or CTO status without private verification remarks, raw evidence, or Finance references. In-app status indicators reflect routing and review while the shared notification delivery service remains unavailable.

## Overview and employment history

Overtime Overview provides monthly, department, employment, and work classification breakdowns over authorized employee scopes. Counts use target work dates. Minute totals use company-local calendar segments, including segments across month boundaries. Requested, approved, and verified totals reflect the corresponding source records and current verification revision. Scope-specific links open the Requests and Verification workspaces.

Employee 201 shows recent request, verification, and compensation history under `overtime.history.read`. Employee Offboarding uses the same source read to surface pending requests, verification, and compensation for review. The offboarding review is informational. Overtime records retain the source company and employment through transfers and concurrent employment. Employee Files remains the source for authorized supporting documents.

## Baseline

- API baseline `66af0cb9c426069e08835386f3f42b10d1c557e9` passed `dotnet test HrisSys.slnx -c Release` with 274 tests (62 unit, 2 architecture, 121 integration, and 89 API).
- UI started at `2603a6cd33b3728a257d9b0f989c5a07feb85979` with existing local changes. Those changes were independently committed and pushed as `0093020b3345f9a9f95a9abd821d3174cff102ce` during inspection. The first `npm test -- --maxWorkers=2` run had 184 passing tests and one Employee Directory failure. The failing test passed by itself on both commits. The full retry at `0093020` had 182 passing tests and three failures in the Employee Directory, sidebar logo, and Positions tests.
