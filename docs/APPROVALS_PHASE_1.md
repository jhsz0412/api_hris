# Approvals Phase 1

For workflow administration and route preview, see [Approvals Phase 2](APPROVALS_PHASE_2.md).

Approvals owns the SQL Server `Approvals` schema. DatabaseSetup applies `InitialApprovals` after Organization, Identity and Navigation. It creates the approval tables and seeds the shared application type registry. Organization owns the company, department and employment records referenced by the schema.

## Schema

| Table                                    | Purpose and constraints                                                                                                                                                                                                                                                                                  |
| ---------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ApplicationTypes`                       | Code-owned registry with stable unique codes and IDs. `IsEnabled` controls configurability. `IsConsumerAvailable` tracks whether the owning module can submit.                                                                                                                                           |
| `Workflows`                              | Company-owned revisions, unique by company, application type, code and version. Stores approval mode, coverage mode, effective dates, level limit, audit fields and a SQL Server row version.                                                                                                            |
| `WorkflowLevels` and `WorkflowApprovers` | Consecutive levels from 1, enforced by the domain, with explicit Any One or All Required and self-approval defaulting off. Unique level numbers and approver employments within their parents.                                                                                                           |
| `WorkflowCoverage`                       | One employment or department per row, matching the workflow coverage mode. Filtered unique indexes prevent duplicates. All Employees has zero rows.                                                                                                                                                      |
| `Requests`                               | One snapshot per submission cycle. Its company, application type, workflow ID and version must match the referenced workflow. The submission key is unique within the company, while the source record ID can recur across cycles. Stores the mode snapshot, timestamps, decision count and row version. |
| `RequestLevels` and `Tasks`              | Frozen level names, completion rules, self-approval settings and approver employment IDs. Level numbers and task assignments are unique within their parents. Each task has a row version and can store its decision time and comment.                                                                   |
| `AuditEvents`                            | Append-only history through tracked writes, with typed events, optional entity and actor IDs, correlation ID, UTC timestamps and an optional level number. Audit events carry no comments or sensitive application fields.                                                                               |
| `OutboxMessages`                         | One terminal outcome message per request. Stores JSON with identifiers and the outcome, plus the UTC event time, processing time and attempt count.                                                                                                                                                      |

The registry enables configuration for `OVERTIME`, `LEAVE`, `OFFICIAL_BUSINESS` and `CHANGE_SCHEDULE`. All four have consumer availability set to false in Phase 1.

## Workflow selection and snapshots

A future submission integration supplies authorized, current employment facts for the company business date. The domain resolves active workflows of the same company and application type. It evaluates inclusive dates in the company time zone, with a blank end date open-ended. Eligible applicants match explicit employment coverage first, current department second and All Employees last. Two matches at the winning priority block submission.

Department and All Employees scopes are dynamic. A future submission uses the applicant’s current department and eligibility. Explicit scope stores selected employment IDs. Each level’s named approvers must resolve to company employments. When self-approval is disabled, the domain removes the applicant’s employment and any other employment of the same person. An unavailable approver, an ineligible remaining approver or an empty level blocks submission.

A request freezes the selected revision, approval mode, levels and task assignments. Subsequent configuration changes use a new workflow version and can deactivate the old version for future submissions. An existing request continues under its snapshot. Retrying the same submission uses the same key. Resubmission after rejection uses a new key and creates a new cycle for the same source record.

## State transitions

| Record  | Transition                                                                                                                                                                                                                                                                                                               |
| ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Request | Starts Pending. Moves to Approved once every level is approved. One valid rejection moves it to Rejected immediately. The terminal states record a UTC completion time.                                                                                                                                                  |
| Level   | Starts Waiting. Sequential requests activate level 1 first and activate the next level after approval. Parallel requests activate every level on submission. An Active level becomes Approved when its completion rule is met, or Rejected upon a valid rejection. Unfinished levels close when the request is rejected. |
| Task    | Starts Waiting and becomes Pending when its level activates. Only the assigned company employment may approve or reject a Pending task. Any One closes the remaining tasks on that level after the first approval. Rejection closes all other unfinished tasks. Existing decisions are retained.                         |

Every decision increments the request’s decision count, so SQL Server checks the request row version even when separate tasks are decided concurrently. A future decision operation must load the full request graph, authorize the company and action using scoped permissions, and persist the state change, audit events and terminal outbox message in one transaction.

Phase 1 supplies domain transitions and persistence. Workflow administration, submission and decision APIs, scoped permission enforcement at those entry points, approval screens, consuming-module integrations and outbox delivery are later work. The API host has no Approvals routes or runtime persistence registration in this phase.
