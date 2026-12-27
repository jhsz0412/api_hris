# Approvals Phase 3

See [the consumer integration contract](APPROVALS_INTEGRATION.md) for source intent recovery and outcome delivery.

The execution engine provides internal submission, task decision, cancellation and request-state services. The portal continues to provide workflow management and route preview. Application submission, the task inbox and outcome delivery are future integrations.

## Submit an application

An owning module registers one read-only `IApprovalSubmissionSource` implementation for its stable application type code. It authenticates or otherwise authorizes the calling operation, verifies that the source record belongs to the selected company and applicant, and reports whether it can start a new cycle. The code registry must enable the type and mark its consumer available. Overtime, Leave, Official Business and Change Schedule remain available for workflow configuration only.

Call `ApprovalSubmissionService.SubmitAsync` with the company, application type code, source record ID, applicant employment ID and submission key. Use the same key on a retry. An authorized retry of the same company, type, source and applicant returns the original cycle and its current status without resolving a new workflow. A company-scoped key used for a different source or applicant conflicts. A pending or approved cycle prevents a second cycle for the same source. After rejection or cancellation, the owner can issue a new key if the source is eligible for resubmission.

Submission uses the company’s business date, the applicant’s effective department and current eligibility, and the Employee → Department → All Employees selection rules. The engine resolves eligible company employments for the selected workflow revision. Self-approval is governed by each level. A level that disallows self-approval excludes the applicant’s employment and any other employment of the same person. A missing workflow, ambiguous match, missing or ineligible configured approver, or a level left empty blocks submission. The selected revision, levels and approver assignments are frozen in the new cycle.

## Decisions and cancellation

| Internal method | Authorization and result |
| --- | --- |
| `ApprovalTaskService.DecideAsync` | Requires a signed-in actor with `approvals.tasks.decide` in Own or Organization scope, a currently eligible company employment and ownership of the task. Rejection requires a nonblank comment. An exact retry of the recorded decision and normalized comment returns the existing result. A different decision or comment on a decided task conflicts. |
| `ApprovalTaskService.CancelAsync` | The applicant can cancel a pending request with `approvals.requests.cancel` in Own scope. Organization scope on that permission allows administrative cancellation within the selected company, including for an authorized administrator without an employment link. Cancellation closes unfinished levels and tasks and preserves completed decisions. Repeated authorized cancellation returns the cancelled cycle. |
| `ApprovalTaskService.GetStateAsync` | An authorized applicant, assigned approver or company cancellation administrator can see the cycle, level and task states. The service looks up current eligibility to expose unavailability and blocking. |

Sequential requests activate level 1, then activate each next level after approval. Parallel requests activate every level on submission. Any One closes unused sibling tasks after one approval. All Required waits for every task in the frozen level. A rejection immediately ends the request and closes remaining work. Final approval requires every level to be approved.

An unfinished task becomes unavailable when its assignee no longer has a currently eligible employment. An active All Required level is blocked if any unfinished task is unavailable. An active Any One level is blocked when no unfinished task has an eligible assignee. Waiting levels report their own blocking condition so callers can show upcoming problems. The request-level indicator reflects active levels. An unavailable approver leaves the request pending and the snapshot intact. Eligibility changes are visible the next time the state is read.

## Transaction and migration behavior

Submission checks, snapshot writes and submission audit events commit in one Approvals transaction. A shared company workflow lock keeps the selected revision stable during creation. Company-scoped submission-key and source locks prevent concurrent duplicate cycles. Decision and cancellation commands take the same request lock before loading the full snapshot, and SQL Server row versions provide a second concurrency check. Mutations, append-only audit events and one terminal outbox message commit together. Failed writes roll back as a unit.

Audit events record identified actors where available, timestamps in UTC, correlation IDs, task decisions and level transitions. Decision comments stay on tasks. Outbox messages contain the request and source identifiers and the terminal outcome. Phase 3 writes those messages for approval, rejection and cancellation.

`AddApprovalExecution` expands existing SQL constraints to accept Cancelled requests and cancellation outbox messages. It keeps existing snapshots, decisions and audit history. After cancellation records exist, a database downgrade to the older constraint set requires a reviewed recovery plan. DatabaseSetup synchronizes the two execution permissions through the existing registry.
