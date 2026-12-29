# Onboarding Management

## Phase 0 — Architecture inspection

Both active checkouts start clean on `dev` and match the remote heads, backend `df357a5` and frontend `25a88c3`. The active workspace is `C:\Development\HrisSys` with frontend in `ui_hris`. The requested nested path under `C:\Development\HRIS` is absent.

| Owner | Onboarding integration |
| --- | --- |
| Recruitment | Discover completed hires by the immutable completed offer and explicit company employment linkage recorded by hiring conversion. Add a narrow Recruitment application read contract for discovery. Do not infer hires from candidate or offer identity fields. |
| Organization | Use company employment IDs, current department and position, and authoritative start date. Resolve direct hires and staff assignments through Organization application contracts. |
| Personnel | Check contract readiness through a company-scoped Personnel read contract. Contract drafting, signing, and activation remain Personnel operations. |
| Employee Files and Employee 201 | Evaluate existing requirement and verified document metadata through Organization services using the appropriate company and employee authorization. Reuse existing document routes. Surface onboarding history as a link to Onboarding. |
| Identity and Navigation | Reuse current session, company-qualified grants, employee linking, permission registration and the seeded menu. Use a read contract for account readiness. |
| Approvals | Onboarding uses assigned checklist tasks and explicit HR completion. Existing source records retain their own approval workflows. |
| Notifications | General Notifications contains scaffolding. Use derived in-app deadline indicators if shared delivery remains unavailable. Recruitment's external applicant email transport is scoped to Careers. |

The Phase 0 baseline had no Onboarding project or frontend feature. The implementation follows the existing modular structure and shared UI. Snapshot checklist definitions on assignment, retain source identifiers, and evaluate source readiness in the owning modules.

## Progress

| Phase | Backend | Frontend | Verification |
| --- | --- | --- | --- |
| 0. Architecture inspection | `f11e211` | | Git baselines and source contracts |
| 1. Templates | `05124f3` | `6d6acac` | API and DatabaseSetup builds, seven integration and four API tests, frontend build, lint and route test |
| 2. Employment and hiring | `0ab1b15` | `3212e4a` | API build, eight integration and four API tests, frontend build, lint and route test |
| 3. Checklist actions | `99506f3` | `ef47f31` | API build, seven integration tests, frontend build, lint and route test |
| 4. My Onboarding | `605d41b` | `19a2656` | API build, seven integration and four API tests, frontend build, lint and route test |
| 5. Overview and completion | `b3f6734` | `b7b7ee3` | Seven integration and four API tests, frontend build, lint and six tests |
| 6. Verification and polish | See phase commit in Git | `d9094ba` | Full build and regression runs, 13 targeted backend tests, EF and isolated DatabaseSetup checks |

## Templates

Select one company and open Onboarding Templates. The read grant allows inspection and the manage grant allows changes in the selected write company. A company default must be active and unrestricted by department or position. DatabaseSetup inserts a starter checklist only for a company that has no templates. The additive schema stores the ordered definition, revision, row version and audit history.

## Employee initialization

Recruitment supplies completed offer references and Organization supplies the company employment and start date. HR chooses a coordinator and target date. Templates matching both department and position take precedence over single matches, then the company default. A tie requires explicit selection. Initialization snapshots tasks and preserves references without copying employee or offer data.

## Task actions

Company staff can start or complete assigned tasks. Managers can assign or waive tasks with recorded reasons. Source-backed tasks derive readiness from existing Personnel contracts, Employee Files compliance and Identity employee membership. Source completion cannot bypass the owner check. Dates use the company calendar, and writes use the onboarding row version.

## Employee self-service and reminders

My Onboarding requires the self-service grant and an authenticated employment in the selected company. Staff-only history is excluded. Employees can complete manual tasks or acknowledge instructions only when the task uses the Employee role and is assigned to their own employment. Tasks due within three company-local days and overdue tasks are derived on each view without generating duplicate notifications. Shared notification delivery is unavailable, so reminders are in-app only.

## Overview and final completion

Overview shows Recruitment hires awaiting initialization, active and completed records, pending and overdue tasks, and active targets due within seven company-local days. Employee Onboarding can filter by status, employee and pending or overdue work. Employee 201 links to that employment�s onboarding history. Authorized staff finalize only after all mandatory tasks are completed or have recorded exemptions; contracts, employee documents and account readiness are rechecked. Reopen and cancel require reasons. Completion records the actor and UTC timestamp, and all lifecycle actions retain audit history.

## Rollout and verification

Run DatabaseSetup for the intended environment to apply the four additive Onboarding migrations and seed navigation, the permission registry, and missing starter templates. Staff need company-wide grants for template and employee workspaces. Grant `onboarding.self.own` with Own scope to employee roles that should use My Onboarding. Staff task actions require the task action grant and current assignment, or onboardings management access.

Document task definitions reference existing active required Employee Files types. A requirement that stops applying or loses qualifying evidence remains unresolved until the source qualifies or HR records an onboarding waiver. Employee Files remains the owner of document content and exemptions. Staff with Recruitment access can open the linked accepted offer in its existing workspace.

DatabaseSetup ran twice against a newly created LocalDB database. SQL Server reported four Onboarding migration history rows and exactly one starter template. EF reported no pending model changes and generated idempotent migration SQL. Production databases were untouched.

The full backend solution built. Tests returned 235 passes and eight failures that reproduced at the pre-Onboarding baseline `df357a5`. Six Leave API tests use an expired fixture clock, one Approvals API test expects an older application-type registry, and one Approvals SQL test expects an older seed count. The 13 targeted Onboarding, Recruitment, and Navigation backend tests passed. The frontend build, lint, and all 159 tests passed.

The subsequent Leave and Approvals maintenance resolved the eight baseline failures. The full backend rerun passed all 243 tests. See [Leave test clocks](LEAVE_MANAGEMENT.md#api-test-clocks) and [Approvals registry verification](APPROVALS_INTEGRATION.md#registry-verification).
