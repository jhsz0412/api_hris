# Leave management

Leave policies, working calendars and balances belong to one company. Portal reads send `X-Company-Id` and `X-Company-Ids` for that company. Writes require an explicit `X-Company-Id`. The server checks that the selected company is active and the caller has the required permission there.

## V2 Phase 0 inventory

- Leave Types already provides company ownership, paid status, employment-type overrides, notice, attachment rules and row-version checks. V2 adds entitlement, tenure and job-classification rules, permitted portions and credit lifecycle settings to these policies.
- Leave periods and the append-only ledger already handle manual credits, adjustments, reservations, consumption, cancellation reversals and Overtime CTO. V2 adds bulk allocation, scheduled credit previews and execution, carryover, expiration and balance visibility through the same accounts.
- Drafts and submissions already resolve Scheduling's published working intervals, including overnight and split shifts, and store covered intervals for historical reads. V2 adds hourly filing, checks filed Overtime before submission and keeps the existing approval and attachment workflows.
- The existing Leave Administration and My Leave pages provide scoped approval history. V2 adds summary, calendar and balance views on those pages. The holiday and workweek editor remains in Scheduling. Offboarding continues to use the existing Leave administration and source-owned application contracts.

## Phase 1: leave policies and working calendar

Leave V2 adds optional annual entitlement, manual/monthly/annual credit methods, minimum tenure measured from the current employment start, and eligibility by the Organization position's job classification. A company can restrict filing to full, half or hourly portions, set a maximum advance filing window, cap carryover and set credit expiration in calendar days. Existing policies retain manual crediting, full and half days and their prior notice and eligibility. Policy edits use the existing row version and the existing `LEAVE` workflow. Companies configure their own statutory and company policies.

The Leave module owns the `Leave` SQL schema. The additive migration `20261227161516_InitialLeave` creates `LeaveTypes`, `LeaveTypeEligibility`, `CompanyWorkweeks`, `LeaveHolidays` and `AuditLogs`. Cross-schema foreign keys reference `Organization.EmploymentTypes` by `(CompanyId, EmploymentTypeId)`.

### Entities and rules

- **LeaveType** — company-owned code (unique per company, case-insensitive), name, optional description, paid/unpaid flag, whether a balance is required (`requiresBalance`), whether supporting attachments are required (`requiresAttachment`), minimum notice in calendar days, optional maximum days per request, default eligibility, active flag and audit timestamps with a `rowversion`. Inactive types remain readable for history but cannot be used for new requests in later phases.
- **LeaveTypeEligibility** — optional per-employment-type overrides for a leave type. When no row exists for an employment type, `defaultEligible` applies. Overrides reference active or inactive employment types owned by the same company.
- **CompanyWorkweek** — one row per company with Monday–Sunday working-day flags. At least one day must be working.
- **LeaveHoliday** — company-scoped non-working dates with a name and `rowversion`. Dates are unique per company.
- **Working calendar coverage** — a company has a working calendar only after its workweek is saved. When coverage is missing, leave calculation previews and requests are rejected with a conflict; holidays alone do not provide coverage.

### Calculation rules

- Calculations use the company time zone (resolved from Organization company settings) and company-local dates. `localToday` is the current date in that time zone. The minimum notice check compares the start date against `localToday + minimumNoticeDays`; `earliestStartDate` is returned for display.
- Only eligible working days count. Saturdays/Sundays or other non-working days and company holidays are skipped. Holidays that fall inside the requested range are returned in `holidaysInRange`.
- A day may be selected as a full day (1) or half day (0.5). Invalid selections (duplicate dates, unknown dates, half days on non-working days, or days outside the range) and zero-day results are rejected.
- The preview result reports the daily breakdown, total days, working days in the range, the notice rule, the maximum-days rule and optional eligibility for a supplied employment type. Previews are calculated on the server and are non-authoritative until a request is submitted in a later phase.
- Rotating shifts, night shifts and other schedules that do not follow a fixed company workweek are out of scope for this calendar. They require the Scheduling module.

### Permissions

| Permission | Scope | Allows |
| --- | --- | --- |
| `leave.policies.read` | Selected company | List/get leave types, policy options, calculation preview |
| `leave.policies.manage` | Selected company | Create/update leave types, change active status, manage employment-type eligibility |
| `leave.calendar.read` | Selected company | Read the workweek, holidays, time zone and local date |
| `leave.calendar.manage` | Selected company | Save the workweek, add/update/delete holidays |

The permissions are registered by Identity seeding and granted to the System Administrator role with the other registered permissions. Leave menu items are seeded idempotently under **Workspace → Leave Management** unless noted:

- **Leave Types** (`/leave/policies`, requires `leave.policies.read`)
- **Working Calendar** (`/scheduling/calendar`, requires `leave.calendar.read`; under **Workspace → Workshift & Schedules**)

### API

All paths are under `/api/leave`. Writes require an explicit `X-Company-Id`; responses include base64 row versions. `PUT` and status changes require the current row version; stale versions return `409`.

| Method | Path | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/types` | `leave.policies.read` | List company leave types with eligibility |
| GET | `/types/{id}` | `leave.policies.read` | Get one leave type |
| GET | `/types/options` | `leave.policies.read` | Company employment types, local date and time zone |
| POST | `/types` | `leave.policies.manage` | Create a leave type |
| PUT | `/types/{id}` | `leave.policies.manage` | Replace a leave type and its eligibility overrides |
| PUT | `/types/{id}/status` | `leave.policies.manage` | Activate/deactivate a leave type |
| POST | `/types/{id}/preview` | `leave.policies.read` | Server-side calculation preview |
| GET | `/calendar` | `leave.calendar.read` | Workweek, holidays, time zone and local date |
| PUT | `/calendar/workweek` | `leave.calendar.manage` | Save the company workweek |
| POST | `/calendar/holidays` | `leave.calendar.manage` | Add a holiday |
| PUT | `/calendar/holidays/{id}` | `leave.calendar.manage` | Update a holiday |
| DELETE | `/calendar/holidays/{id}?rowVersion={base64}` | `leave.calendar.manage` | Delete a holiday |

Policy and calendar writes run in a serializable transaction with a SQL Server application lock per company and resource (`Leave.Policies:{companyId}` / `Leave.Calendar:{companyId}`) and append an audit record containing record keys and changed field names only.

### Frontend

- `/leave/policies` — **Leave Types** directory with search, create/edit dialog, eligibility overrides, activation toggle, details and calculation preview. Visible with `leave.policies.read`; edit controls require `leave.policies.manage`.
- `/leave/calendar` — **Working Calendar** page with the working-week form, missing-coverage warning and holiday directory. Visible with `leave.calendar.read`; edit controls require `leave.calendar.manage`.

Both pages use the portal company selector and clear cached data when the selected company changes.

### Verification

- Unit tests: `tests/HrisSys.UnitTests/LeaveDomainTests.cs` cover day counting, weekly days, half days, holiday exclusion, notice dates, eligibility and validation.
- API tests: `tests/HrisSys.ApiTests/LeavePolicyApiTests.cs` cover policy CRUD, validation, company isolation, audit writes, calendar/preview calculations, holidays, permissions and selected-company enforcement.
- Frontend tests: `ui_hris/src/features/leave/leave.test.tsx` cover leave type creation with eligibility, preview rendering, workweek saving and holiday add/delete flows.
- Model check: `dotnet ef migrations has-pending-model-changes --context LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api` reports no pending changes.

### Limitations

- Scheduling owns the working calendar and holiday data. Leave's calendar routes use a compatibility adapter. The standalone Leave Types preview illustrates policy rules against the fixed workweek. Employee drafts and submissions use the published employee calendar when available.
- Minimum notice days are counted as calendar days prior to the start date in the company time zone; working-day notice rules are not supported.

## Phase 2 — Manual entitlements and ledger

Leave V2 adds **Credit operations** to Leave Balances. HR previews and executes bulk allocations with a reason, monthly or annual accrual for an effective date, capped transfer from the immediately preceding period, and expiration of unused credits. Monthly accrual divides the annual entitlement into twelve rounded installments. Annual accrual is posted once per calendar year. The same credit cycle or allocation key can be safely retried. A switch between monthly and annual crediting takes effect the next calendar year when the previous method already posted credits.

Allocation and lifecycle changes append entries to the existing ledger under the balance transaction lock. Credit expiration is inclusive through the configured credit date plus its expiration days. Use and adjustments draw against credits in posting order. An account with reservations must be reconciled before expiration or carryover. CTO uses its existing Overtime closure path. Available credit for filing excludes balances that expire before the requested leave ends. Expired totals, upcoming expiration and CTO are visible alongside existing balance figures.

`AddLeaveBalances` adds `LeavePeriods`, `LeaveAccounts` and `LeaveLedgerEntries` to the `Leave` schema. Each leave period belongs to a company and leave type. Its start and end dates are inclusive. Periods for the same company and leave type cannot overlap. A period with balance accounts or applications cannot be deleted. Balance-free leave types use periods for application dates and have no balance accounts.

Each account identifies one company employment, leave type and period. HR records one positive opening grant, then makes signed adjustments. Both operations require a reason and an idempotency key unique within the company. An exact retry returns the existing ledger entry and the current account balance. Reusing the key with different data conflicts.

Available days equal granted plus adjusted, minus reserved and consumed. Amounts have two decimal places, and an adjustment cannot make available days negative. The account update, append-only ledger entry and audit change commit together under a company-scoped SQL Server transaction lock.

| Permission | Scope | Portal and API |
| --- | --- | --- |
| `leave.balances.read` | Own or Organization | Workspace → Leave Management → My Balances (`/leave/balances`), `GET /api/leave/balances/me` for the caller's linked company employment |
| `leave.balances.manage` | Organization | Workspace → Leave Management → Leave Balances (`/leave/balances/admin`), `/api/leave/balances` list and options, period management, opening grants, adjustments and recent ledger history |

To apply pending migrations and synchronize permissions and navigation on an existing database, run from Windows CMD with DatabaseSetup configured for the target database.

```cmd
cd /d C:\Development\HrisSys
dotnet run --project src\HrisSys.DatabaseSetup\HrisSys.DatabaseSetup.csproj -- --reference-only
```

## Phase 3 — Leave application drafts

Leave V2 adds hourly filing per work date alongside full and half days, including requests covering several work dates. Enter local start and end times. For overnight shifts, the local end can be on the next date. Calculation intersects the requested time with published working intervals, excludes unpaid breaks and split gaps, and charges covered minutes divided by expected shift minutes to two decimal places in the existing day ledger. Flexible shifts use their published reference intervals and required net duration. Hourly leave requires a published shift. Full and half days remain available on the configured legacy workweek.

The preview shows the covered intervals and unexpired balance for the proposed dates. Submission rechecks policy and coverage, preserves the policy version and name, and uses the existing reservation and approval flow. Existing Leave overlap checks compare timed intervals when available and fall back to legacy day portions. Leave rejects overlap with filed Overtime. Overtime submission and Leave writes share Scheduling's company lock so concurrent filings evaluate against committed records.

`AddLeaveApplicationDrafts` adds `LeaveApplications`, `LeaveApplicationDays`, `LeaveAttachments` and `LeaveAttachmentContents`. Applications belong to a company employment and one period. **Workspace → Leave Management → My Leave** supports create, update, delete, list, details and a server calculation preview under `/api/leave/applications`. Editing and deleting require the draft's current row version.

The server checks eligibility, notice, active policy, calendar coverage and the inclusive period range. A day counts as a full day, morning or afternoon. A full day overlaps either half, while morning and afternoon can coexist. Overlap checks include submission-pending, pending and approved applications. Drafts can overlap other drafts. The preview is advisory and draft rules are checked again at submission.

| Permission | Scope | Allows |
| --- | --- | --- |
| `leave.applications.read` | Own or Organization | View own applications and authenticated attachment downloads |
| `leave.applications.manage` | Own or Organization | Calculate, create, edit and delete own drafts and attachments |
| `leave.applications.apply-for-others` | Organization | In addition to the applicable permission above, select another eligible company employment and access applications the caller authored for them |

Attachments are limited to three files per application and 5 MB per file. The upload uses Organization's filename, content signature and malware checks. It stores file metadata and private content in the same database transaction. Removing an attachment or deleting its draft also removes the stored binary. An hourly cleanup removes attachments from drafts inactive for 30 days. The draft survives cleanup. Downloads require application visibility and use `private, no-store`; there are no public file URLs. The portal indicates whether the policy requires supporting files.

## Phase 4 — Centralized Approvals

The Leave V2 Overview in **Leave Administration** counts pending, approved and upcoming approved applications. Users with balance management can also see current-period available and used days, utilization and credits expiring within 30 days. The Leave Calendar in this workspace shows approved work dates for the selected company and optional department. The calendar contains employee names, dates and day quantities. Reasons, medical information, leave type names and attachments are outside the calendar payload.

My Leave shows applicable company policies and, with balance read access, the signed-in employment's balances, upcoming expiration, available CTO and credit transaction history. The existing My Balances route offers the same own-employment ledger view.

Create and activate a `LEAVE` workflow under Approval Workflows. The API registers its source adapter, outcome handler and recovery worker together. `POST /api/leave/applications/{id}/submit` requires the current draft row version. It rechecks policy, employment, dates, overlap and any required attachment. It stores the final day breakdown and a `LeaveSubmissionIntent` with a stable cycle key, then adds a `Reservation` ledger entry for balance-bearing leave. These changes commit together and set the application to `SubmissionPending`.

After commit, Leave calls `IApprovalConsumerService.SubmitAsync`. A receipt moves the application to `Pending`. The recovery worker retries unacknowledged intents with bounded backoff using the same key. A transactionally claimed lease fences stale attempts in the source adapter. Connection failures and timeouts keep reservations in place. A confirmed routing rejection releases the reservation, reports the error and returns the application to Draft. The rejected routing attempt remains recorded. Repeated submission of a live cycle returns that cycle.

An approval consumes the reservation. Rejection and cancellation release it. An outcome arriving before the submission receipt can resolve the same intent and record the request ID. `LeaveApprovalReceipts` holds the event IDs used for deduplication. Leave validates the company, type, source, applicant and cycle, then records the receipt and ledger change in one transaction. A stale outcome cannot change another cycle. Balance-free leave skips ledger entries.

My Leave shows the application state and approval levels. Approval completion and application of the outcome are separate while the outbox delivers. Decision actions are in Approval Inbox.

## Phase 5 — Cancellation and administration

An applicant can cancel a pending request through `POST /api/leave/applications/{id}/cancel`. If approval routing has yet to create a request, the applicant can try again once the request exists. Approvals serializes cancellation against decisions. Leave waits for the authoritative outcome before changing the application status or releasing its reservation.

HR can cancel a whole approved application through `POST /api/leave/administration/{id}/cancel-approved` with the current row version and a reason. This is allowed only before the first calculated leave date in the company time zone. `ConsumptionReversal` compensates for prior consumption. The original approval decision and ledger entries are retained. An exact retry after cancellation does not create another reversal. Partial and retroactive cancellation are deferred.

My Leave can copy a rejected or cancelled application into a separate draft with its original application ID. The new draft uses current rules, and applications with dates that have passed need new dates. Supporting files must be uploaded again. `/leave/administration` filters company applications by employee, type, status and dates. It shows the daily breakdown, approval progress and status history. `LeaveApplicationEvents` records new transitions. On upgrade, existing applications receive a baseline event with their last recorded status.

| Permission | Scope | Allows |
| --- | --- | --- |
| `leave.applications.cancel` | Own or Organization | Cancel a pending approval for the caller's company employment |
| `leave.administration.read` | Organization | List, filter and read company applications, progress and status history |
| `leave.administration.sensitive` | Organization | With administration read, view application and cancellation reasons and download private attachments |
| `leave.administration.cancel` | Organization | Cancel an approved application before its first leave date |

## Verification and deployment

A published overnight shift belongs to the local date it starts. Full-day leave covers all its working intervals. First half and second half split actual working time in two, excluding unpaid breaks, even across midnight or a time-zone transition. The day ledger still uses 1 or 0.5 days. The portal shows each covered interval with its local date, time, and UTC offset. Legacy workweeks provide day-only coverage before the employment's first scheduled date, and later gaps block calculation.

Drafts use the current calendar. A changed calculation must be saved again before submission. Submission holds the company schedule lock and persists calendar revisions and covered intervals alongside the day quantities. Existing submitted applications retain their saved results and historical rows without intervals keep their original day-only display.

The API tests use synthetic employments and test both company selections for one linked person. SQL Server integration tests use disposable LocalDB databases. The real Approvals lifecycle tests cover routing failure, receipt recovery, outcome redelivery, concurrent submissions, competing cancellation and approval, compensation, and ledger reconciliation. Frontend tests cover calculation, retry behavior, private details and clearing the prior company view. No live deployment was validated.

Deployment order follows DatabaseSetup's Organization, Identity, Navigation, Approvals, Leave and Scheduling migration sequence. Configure the target through `ConnectionStrings__HrisSys` or the setup executable's `appsettings.json`, then run the `--reference-only` setup command above. Use Windows CMD from the backend checkout to inspect the migration model and generate idempotent SQL for review.

```cmd
dotnet ef migrations has-pending-model-changes -c LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api
dotnet ef migrations script --idempotent -c LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api -o leave-upgrade.sql
```

After setup, sign in again for synchronized permissions. Configure holidays and publish staff schedules, or use the legacy workweek for employments that have not reached their scheduling effective date. Create a leave type and period, preview and run credits as needed, and activate a `LEAVE` approval workflow. Applicants and delegated authors with access can see their application reasons and files. Company-wide access to sensitive details is controlled by `leave.administration.sensitive`.

Leave V2 adds policy fields, credit-expiration references and hourly snapshots through additive migrations. The company-scoped `IApprovedLeaveCoverageReader` exposes the approved day equivalent, working minutes, covered intervals and the originally recorded paid classification for future Timekeeping and Payroll consumers. Earlier records may have unknown paid classification and retain their stored day and interval data. Pending and cancelled leave are excluded from the approved coverage contract. Full attendance and payroll processing, partial cancellation and retroactive cancellation remain deferred.

Leave V2 release verification passed 74 unit, 137 integration (including SQL Server), 91 API and 2 architecture backend tests, plus frontend lint, build and 205 tests. EF reported no pending model changes for all 15 database contexts. A full DatabaseSetup run followed by `--reference-only` against a disposable LocalDB database left row counts unchanged.

### API test clocks

The Leave API fixture fixes the business clock for Leave, Scheduling, and Approvals calendar scenarios. Identity account sessions use the system clock in that fixture so session expiry stays aligned with real JWT issuance and validation. This lets the same calendar scenarios run on later dates with normal authenticated, company-scoped requests.
