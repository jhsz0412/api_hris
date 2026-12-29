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

## Employee Offboarding

`OffboardingCaseService` lists, details, and initializes company-scoped clearance cases. Each case stores the template name, revision, and ordered task snapshots plus the coordinator, separation dates, source reference, and the authority basis. Final clearance review, execution, and closure arrive in later phases.

Clearance tasks are snapshotted with their category, optional responsible department and assigned responsible person. Reassigning, waiving, and reopening require management write access and append history; starting and completing are available to the assigned employment or an authorized manager (`offboarding.tasks.act`, implied by `offboarding.employees.manage`), while acknowledgments can only be completed by the offboarded employee. A waiver requires a reason and acknowledges when the responsible source no longer qualifies. Overdue is derived from the open effective status and due date. Source verification is evaluated through owning-module read contracts for Personnel contracts, Employee Files requirements, Identity accounts, Leave applications, and Scheduling publications; a source-verified completion that later loses its source reverts to an open display state and can be reopened or waived but not blindly completed. History captures action, actor, time and remarks without deleting prior records. Unresolved tasks never auto-delay the lawful separation date.

Sources are offered only when they belong to the current company and an eligible employment with no open case or linked case. An authorized separation request supplies its own reason and dates. Manual initialization requires documented authority and is blocked while a current separation request exists. Contract and disciplinary entries require the source to be listed and an independent authority reference. Templates resolve by separation reason, department, position, and default precedence; equally specific matches require explicit selection.
