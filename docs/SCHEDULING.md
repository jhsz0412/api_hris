# Scheduling

## Phase 0 enhancement baseline

The existing Scheduling module is reused without rebuilding it. Current reusable pieces are versioned `ShiftDefinitions` with immutable revisions and multiple elapsed-minute `ShiftBreaks`; weekly/rotating `SchedulePatterns` with immutable day snapshots; effective-dated `EmployeeScheduleAssignments`; published `EmployeeScheduleDays` snapshots with row versions and revisions; the `Scheduling` write lock; Change Schedule approvals; the company calendar; and `IEmployeeScheduleCalendar` consumed by Leave, Overtime and the API host adapters.

Missing capabilities identified for Phases 1–7 are shift description/type, split segments, grace period and attendance capture settings, flexible scheduling configurations, nullable overtime overrides and night differential windows, pattern line names/time overrides/locations, Range assignments with working-day rules and bulk conflict preview/replacement, richer published-day snapshots for Overtime/Timekeeping/Payroll contracts, and additive migrations for all new columns/tables. Existing records, published revisions, routes and permission codes remain unchanged. Baseline verification: backend solution built in Release; non-SQL tests passed (2 architecture, 62 unit, 95 integration, 90 API); frontend lint, tests and production build passed.

## Shift definitions

Phase 1 adds optional shift descriptions (up to 500 characters) and explicit shift types: Day, Mid, Night, Split and Flexible. Split shifts store ordered working segments with start/end day offsets and clock times; segments must be chronological, non-overlapping, separated by a gap, start on the work date and end no later than the next day. The overall start/end time and end-day offset are derived from the first and last segments. Existing shifts are backfilled as Day with a single segment. Dated resolution returns both the segment gaps and breaks as unpaid intervals, so expected minutes equal gross segment time minus unpaid breaks. The shift editor previews gross, break, unpaid and net minutes, edits split segments conditionally, and shows type, description, segments and resolved breaks in details.

Phase 2 adds Fixed, Flexible with core hours and Flexible with a required duration. Flexible modes store required net minutes, earliest and latest time-in, latest time-out, optional core hours and a fixed or flexible break rule. Dated previews return the resolved flexible window and expected minutes. Each shift stores a grace toggle, grace minutes (1–240 when enabled) and capture windows of 0–720 minutes before and after the shift. The grace flag selects the future baseline for lateness beyond the threshold. When checked, the baseline is the grace-period end. Otherwise it is the scheduled start. Existing shifts default to Fixed with grace disabled and zero capture windows.

Phase 3 adds nullable shift overtime overrides: maximum application, maximum unpaid break, maximum daily overtime, minimum daily overtime, minimum application overtime, pre/post-shift eligibility, and an auto-break threshold with deduction. Blank fields inherit the company Overtime policy; an explicit `0` maximum or application limit blocks that overtime, a `0` minimum adds no shift minimum, and disabling auto break requires a zero or blank deduction. Overrides can only narrow company and statutory rules. The existing Overtime filing engine applies effective limits, checks minimums per positive overtime date, and applies an auto-break deduction once without stacking it on a larger manual break. Published schedule day views carry the shift overtime snapshot so Overtime previews, submissions and stored plans remain consistent. Shift night differential configuration adds optional Early and Late windows with day offsets and whole-minute times; enabled windows must end after they start, last no more than 24 hours, and must not overlap or double count. Dated previews return resolved night differential intervals. No night differential premium calculation is performed here. The Shift Definitions editor exposes Overtime Settings and Night Differential sections and the details/preview dialogs show configured overrides and resolved windows.

Company administrators manage shift definitions in **Workspace → Workshift & Schedules → Shift Definitions**. The API uses `/api/scheduling/shifts` and the Organization-scope permissions `scheduling.shifts.read` and `scheduling.shifts.manage`. Every request selects a single company and writes require the explicit write company.

A shift has an explicit end-day offset of zero or one and is shorter than 24 hours. Breaks are measured in elapsed wall-clock minutes from the local start. Paid breaks count toward expected minutes. Unpaid breaks are deducted. Overlapping breaks and breaks outside the shift are rejected. Editing or deactivating a shift creates a revision under the same stable shift ID. Existing revision IDs remain available for schedule snapshots.

A work date is the company-local date on which a shift starts. Dated previews resolve the start, end and break endpoints using the company's time zone. An ambiguous or nonexistent endpoint fails validation. A shift spanning a time-zone offset change uses actual elapsed minutes in a dated preview.

## Schedule patterns

**Workspace → Workshift & Schedules → Schedule Patterns** requires organization-scope `scheduling.patterns.read`. Changes require `scheduling.patterns.manage`. Weekly patterns have seven days. Rotations support one to 56 days. Each day explicitly selects a shift revision or rest. New selections use active, current shifts in the same company. A pattern revision retains its original shift revisions when the shifts are edited later.

Date previews require an anchor for cycle day one and a range of up to 93 days. The cycle repeats in both directions from the anchor. Dated shift previews use the same time-zone rules as Shift Definitions.

Phase 4 adds an optional pattern description, line names, location labels and whole-minute time overrides with an end-day offset of 0 or 1. Time overrides require both a start and end time, last 1 to 1439 minutes, apply only to fixed non-split working days and must fit the referenced shift's breaks. Each line stores snapshots of the base shift code, name, type and scheduling mode. Pattern previews resolve the override against the work date and company time zone.

## Assignments and publication

**Workspace → Workshift & Schedules → Schedule Administration** uses `scheduling.schedules.read` and `scheduling.schedules.manage` in the selected company. Preview a department's current employments or an explicit selection. Saving uses the confirmed employment IDs and an immutable pattern revision. Each employment's effective date ranges are inclusive and cannot overlap.

Phase 5 adds named Range and Template assignments with `createdAtUtc`, effective dates, calculated duration, remarks, and bulk employee selection. Administrators can search eligible targets by employee name or number, filter by department, load all authorized results when filters are blank, select individual authorized results or select all, and preview before saving. Range assignments select an active company shift revision and ISO weekday working days (Monday=1 through Sunday=7); unselected days are rest days, omitted weekdays default to all seven, and empty working-day lists are rejected. Range saves generate hidden system weekly pattern revisions anchored on the Monday of the effective week. Template assignments reuse an existing pattern revision and support a rotation start position from 1 to the pattern cycle length, which anchors effective-from to the selected cycle day. Invalid combinations, out-of-scope or ineligible employments, invalid date ranges, duplicate or overlapping assignments, conflicts with published or historical schedules, overnight overlaps, approved/pending Leave, and existing submitted or approved Overtime are reported during preview as typed conflicts with replaceability flags. Saving requires `canSave`; explicit `replaceConflicts` replaces conflicting future assignments, retires future published rows for replacement with a new revision number, and acknowledges affected Leave/Overtime without modifying those records while preserving historical schedules.

Assignment preview and save accept optional idempotency `operationId` values; replays return the original assignment rows and mismatched fingerprints are rejected. Publication preview and publish accept the same operation key, replay prior results without creating duplicate revisions, and accept `replaceConflicts` for explicitly authorized replacement of future published work while retaining historical published rows. The additive `EnhanceScheduleAssignments` migration adds the new columns/table, backfills template assignment names from pattern names and effective dates, derives rotation start positions from existing anchors/cycles, defaults legacy assignment types to Template, and stores generated Range patterns outside the management pattern list.

Publish up to 93 days for up to 100 employments at a time. A publication preview is advisory. The write transaction recomputes the preview, checks scheduled intervals against adjacent published dates and creates only missing rows. It preserves earlier published work and rest days. Dates without an effective assignment block the batch. The row stores the company time zone, source revisions, working interval, paid and unpaid breaks, and expected minutes.

**Workspace → Workshift & Schedules → My Schedule** uses `scheduling.mine.read` with Own or Organization scope and reads only the signed-in employment in the selected company. Both the page and the `IEmployeeScheduleCalendar` contract distinguish work, rest and missing coverage.

Phase 6 adds shift type, overnight status, working intervals, breaks, flexible arrival and core hours, and holiday names to publication results and My Schedule. Schedule Administration can open the stored publication revisions for an employment and work date with `scheduling.schedules.read` in the selected company. Revisions retain the original working intervals and break snapshots and their references to immutable shift revisions.

Publication previews identify affected Leave and Overtime records and a publish with affected records requires an explicit reconciliation acknowledgement. Change Schedule still blocks application when pending or approved Leave covers the work date. Overtime conflicts block automatic application of approved schedule changes until resolved or handled through an authorized HR override. HR previews show affected Overtime record IDs and direct overrides require acknowledgement. Existing Leave and Overtime records retain their current status and snapshots.

Timekeeping Foundation exposes read-only expected work at `/api/timekeeping/expected-work` under the attendance read permission and Organization employee scope. Payroll can consume the published working intervals, shift breaks, flexible configuration and night differential windows through its read-only compensation schedule contract. These contracts expose schedule inputs for future attendance and payroll processing.

## Calendar ownership and holidays

Scheduling owns the working calendar. **Workspace → Workshift & Schedules → Working Calendar** (`/scheduling/calendar`) is the single management page. Existing Leave calendar links redirect to it and the legacy API delegates reads and writes to Scheduling using the existing `leave.calendar.read` and `leave.calendar.manage` permissions.

The additive migration copies workweeks and company holidays from Leave, preserving holiday IDs and audit data. The insert checks natural keys so it can be repeated without duplicating rows. Legacy tables are retained for history and protected from writes. Stop old API instances before applying the migration. DatabaseSetup applies Leave migrations before Scheduling; start the updated API after setup succeeds.

Company holidays override published work unless a work exception explicitly authorizes it. Before an employment's first scheduling effective date, the legacy workweek can supply day-only coverage. Starting on that date, unpublished days report missing coverage. Published days always take precedence over the legacy workweek. The effective calendar contract provides working intervals excluding unpaid breaks, time zone, expected minutes, and source revision where available. Legacy workweeks have no shift intervals or expected minutes. Holiday status carries no payroll treatment.

## Change Schedule

**Workspace → Workshift & Schedules → Change Schedule** lets employees draft and preview a shift or rest replacement for a future published work date. Activate a `CHANGE_SCHEDULE` workflow before submitting. Scheduling saves the intent and stable cycle key before calling Approvals. A hosted worker retries unacknowledged submissions with the same key. The inbox owns decisions and cancellation races. Scheduling tracks its application result separately.

An approved change checks the original revision, current employment, adjacent shift intervals, and pending or approved Leave. Scheduling and Leave writes share a company transaction lock. A valid replacement appends a published revision. If validation fails, the original published data stays available and HR can dismiss the conflict with a reason or submit a separate direct override against the current revision.

| Permission | Scope | Use |
| --- | --- | --- |
| `scheduling.changes.read`, `scheduling.changes.manage`, `scheduling.changes.cancel` | Own or Organization | Read and prepare own applications, submit and cancel pending approvals as the applicant |
| `scheduling.changes.apply-for-others` | Organization | Prepare applications for selected company employments with the applicable read or manage grant |
| `scheduling.overrides.manage` | Organization | View company applications with the read grant, apply direct overrides, authorize holiday work, and dismiss conflicts with a reason |

Replacement is limited to an entire future work date. Shift swaps and retroactive corrections are deferred.

## Leave integration

Leave reads the effective employee calendar for previews, drafts and submissions. Overnight work belongs to its start date. Full days cover the shift's working intervals. Each half covers half of actual working time, excluding unpaid breaks, and is still charged as 0.5 days. Leave persists the calendar revision, time zone and covered intervals with each submitted day. A change since the draft was saved requires a recalculation. Published days are preserved on repeated publication, and adding a day or applying a replacement checks for pending or approved Leave under the same company transaction lock.

Legacy workweeks lack time intervals. Existing submitted Leave snapshots keep their original data.

## Phase 7 migration and verification

`CompleteSchedulingReferencesAndFlexibleWindows` adds nullable company work-location references to pattern lines and defaults four new flexible time offsets to the work date for existing revisions. The template editor uses the selected company's Organization work locations and saves the label with the referenced line. Existing labels remain available. New template revisions validate adjacent days across the entire cycle, including the last day into the first day. Flexible arrival, departure and core times can use next-day offsets. New configurations require sufficient time for net work and fixed breaks at the latest allowed arrival.

DatabaseSetup applies the additive Scheduling migrations after Leave. LocalDB regression coverage upgrades a pre-enhancement overnight shift and checks the original revision and backfilled segment. Use Windows CMD from the backend checkout for model verification and setup against your intended target.

Release verification passed 72 unit, 137 integration (including SQL Server), 91 API and 2 architecture tests. EF reported no pending model changes for Scheduling, Organization, Leave, Overtime or Timekeeping and generated the idempotent Scheduling migration script. Two full DatabaseSetup runs preserved row counts across 223 tables in a disposable LocalDB database.

```cmd
cd /d C:\Development\HrisSys
dotnet ef migrations has-pending-model-changes -c SchedulingDbContext -p src\Modules\Scheduling\Scheduling.Infrastructure -s src\HrisSys.Api
dotnet ef migrations has-pending-model-changes -c LeaveDbContext -p src\Modules\Leave\Leave.Infrastructure -s src\HrisSys.Api
dotnet ef migrations script --idempotent -c SchedulingDbContext -p src\Modules\Scheduling\Scheduling.Infrastructure -s src\HrisSys.Api -o scheduling-upgrade.sql
dotnet run --project src\HrisSys.DatabaseSetup\HrisSys.DatabaseSetup.csproj -- --reference-only
```
