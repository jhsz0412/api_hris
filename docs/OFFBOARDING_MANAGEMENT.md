# Offboarding Management

## Architecture

The existing Offboarding backend projects and frontend feature are registered scaffolds. The active backend and frontend started clean on dev at `a29a82d` and `d9094ba`, respectively.

| Owner | Integration |
| --- | --- |
| Organization | Owns employment, separation reasons, company status transitions, assignment history and access eligibility. The existing status-change service is guarded and audited. A separation operation needs explicit authority, company-local date checks and a stable execution reference. |
| Personnel | Owns contracts and movement processing. Contract expiry closes a contract and does not authorize employment separation. Reuse its termination and expiry services. |
| Employee Relations | Owns case, decision and action history. The dismissal recommendation executor deliberately leaves employment changes to an authorized manual process. Treat recommendations as source references. |
| Approvals | Reuse source adapters, persisted submission intent, outcome handling and idempotent recovery. Internal approval and HR confirmation of a resignation's effectiveness are separate decisions. |
| Identity | Sessions belong to a principal and company eligibility is resolved by CompanyAccess. Gate effective access changes on Organization confirmation and preserve other employment and independent roles. |
| Leave and Scheduling | Leave owns cancellation, balance rules and ledgers. Scheduling owns assignments and historical published days. Expose follow-up in the owning workflows when the requested resolution cannot be automated safely. |
| Employee Files and Employee 201 | Reuse authorized original documents and link to Offboarding history. Keep exit interview and confidential records under separate access controls. |
| Recruitment | Use the existing manpower request workflow for authorized replacement hiring. |
| Onboarding and Notifications | Reuse ordered checklist, audit and row-version patterns. Review unfinished onboarding separately. Notifications is a scaffold, so use in-app indicators. |

Clearance, execution, and closure are separate. Only an authorized and due separation may change an employment. Reconciliation and execution evidence must survive retries. Clearance, contract expiry, and a disciplinary recommendation never trigger employment separation by themselves.

## Progress

| Phase | Result | Verification |
| --- | --- | --- |
| 0 | Source ownership and scaffolds verified | Both Git histories, remote heads and owner application contracts inspected |
| 1 | Offboarding Templates use existing separation reasons, company applicability, ordered tasks and non-overwriting starter seeding. | API and DatabaseSetup build, seven integration and five API tests, frontend build, lint and route test |
| 2 | Separation Requests use centralized approval cycles and separate HR authority. Optional notice guidance is set per company and reason through Offboarding:Companies:<company-id>:NoticeDays:<reason-id>. | Ten targeted API tests, ten SQL and Navigation integration tests, frontend build, lint and route test |
| 3 | Employee Offboarding initializes from duly authorized separation requests, discovered Personnel contract or Employee Relations dismissal sources, or manual HR authority. One open case per employment and one case per source are enforced, template tasks are snapshotted, and unfinished onboarding is flagged without copying tasks. | Offboarding SQL integration tests, frontend build, lint and route test |
| 4 | Clearance tasks support responsibility and department assignment, due dates and instructions, Pending/InProgress/Completed/Waived status with derived overdue, remarks and resolution audit, reassignment, reopening, authorized waiver reasons, row-version concurrency, and source verification for contracts, employee documents, accounts, leave and scheduling. Template tasks include clearance categories and optional responsible departments; source-verified completion reverts to open when a source no longer qualifies. | Offboarding SQL integration tests, EF pending-model check, frontend build, lint and route test |
| 5 | My Offboarding provides self-service task completion and acknowledgment with in-app pending/overdue indicators and Employee Files links. Lightweight exit interviews support employee draft/submit or HR recording, structured feedback, optional ratings and comments, HR review/close, row-version concurrency, and restricted HR notes isolated from employees and non-confidential HR readers. | Offboarding SQL integration tests, EF pending-model check, frontend build, lint and component tests |
| 6 | Final clearance review, cancellation/reopening, due effective-separation queue, resumable execution, Organization employment status transition, Personnel contract and Leave reconciliation, Scheduling follow-up, scoped Identity membership revocation, final-pay handoff, obligations, and closure. Execution steps are persisted independently and retries are idempotent. | Seven focused backend tests, five Offboarding UI tests, frontend build/lint, API build, and Offboarding/Organization/Identity EF model checks |

## Employee Offboarding

`OffboardingCaseService` lists, details, and initializes company-scoped clearance cases. Each case stores the template name, revision, and ordered task snapshots plus the coordinator, separation dates, source reference, and the authority basis.

Clearance tasks are snapshotted with their category, optional responsible department and assigned responsible person. Reassigning, waiving, and reopening require management write access and append history; starting and completing are available to the assigned employment or an authorized manager (`offboarding.tasks.act`, implied by `offboarding.employees.manage`), while acknowledgments can only be completed by the offboarded employee. A waiver requires a reason and acknowledges when the responsible source no longer qualifies. Overdue is derived from the open effective status and due date. Source verification is evaluated through owning-module read contracts for Personnel contracts, Employee Files requirements, Identity accounts, Leave applications, and Scheduling publications; a source-verified completion that later loses its source reverts to an open display state and can be reopened or waived but not blindly completed. History captures action, actor, time and remarks without deleting prior records. Unresolved tasks never auto-delay the lawful separation date.

Sources are offered only when they belong to the current company and an eligible employment with no open case or linked case. An authorized separation request supplies its own reason and dates. Manual initialization requires documented authority and is blocked while a current separation request exists. Contract and disciplinary entries require the source to be listed and an independent authority reference. Templates resolve by separation reason, department, position, and default precedence; equally specific matches require explicit selection.

`My Offboarding` (`/offboarding/mine`, permission `offboarding.self.own`) returns only the signed-in employee's own open or historical cases, with only their assigned tasks and related task history. Employees can start or complete their own manual tasks and acknowledge acknowledgment tasks; they cannot act on HR-owned or source-verified tasks, and a company write guard is still required. In-app status text shows pending and overdue task counts, and document source links open the employee's own Employee Files area.

Exit interviews are lightweight records attached to an offboarding case, not part of clearance validity or a separation condition. Employees can draft and submit their own feedback with at least one structured feedback field and optional 1–5 ratings; HR with management write can draft, record, review, and close interviews, and HR can also record an interview without the employee. Submitted interviews remain editable by the employee until reviewed; reviewed and closed interviews are locked. HR-only notes require `offboarding.confidential`: they are omitted from employee views and masked for HR readers without that permission, while still counting as present. Every write uses row-version concurrency and audit history. Notifications remain in-app indicators because the Notifications module is still a scaffold.

## Final Clearance and Effective Separation

Final clearance review checks every mandatory task and current source-verification requirement. Optional unresolved tasks become audited follow-up obligations. Review can be reopened or cancelled before execution starts; once execution starts, the case cannot be cancelled or returned to clearance. Effective execution is available only on or after the company-local effective date and is shown in the authorized due queue.

Execution records a stable reference and checkpoints for Personnel contract reconciliation, Leave review/cancellation, Scheduling review, Organization employment separation, and Identity access. A failure leaves the case pending with its last error and completed checkpoints so an authorized operator can retry. Organization remains authoritative and maps the existing `Resignation`, `Retirement`, and `Termination or Dismissal` separation reasons to their corresponding configured status codes; other separation reasons use `SEPARATED`. Missing status configuration or a disallowed transition fails explicitly. Current assignments ending by the effective date are closed; future assignments are retained and cannot block the employment separation.

Personnel contracts eligible for termination are handled through Personnel's existing service. Future approved leave is cancelled through Leave; started leave and unresolved applications become follow-up obligations. Published Scheduling work after the effective date becomes a follow-up obligation because Scheduling has no safe separation-specific cancellation contract. Identity memberships for the separated company employment are disabled after Organization confirms separation. Sessions are revoked only for principals with no remaining active company membership, preserving access through other employments.

Execution does not calculate final pay or deduct obligations. HR records a Payroll handoff status and reference, then closes the executed case after all follow-ups are resolved or waived and the handoff is complete or documented not applicable. Neither clearance, final-pay status, nor follow-up obligations delay the Organization employment transition.
