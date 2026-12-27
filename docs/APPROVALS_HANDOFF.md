# Approvals verification and handoff

Leave is the first consumer of Approvals and is available for submission when its integration is registered. The Leave tests exercise the real Approval engine and its outcome delivery on disposable SQL Server. Overtime, Official Business and Change Schedule are available for workflow configuration and route preview. Live deployment remains unvalidated.

## Data and access

| Data | Purpose |
| --- | --- |
| `ApplicationTypes` | Stable application codes, display names, owning modules, configuration availability and consumer availability |
| `Workflows`, `WorkflowLevels`, `WorkflowApprovers`, `WorkflowCoverage` | Company-owned versions, named company employments, completion rules, effective business dates and dynamic or explicit coverage |
| `Requests`, `RequestLevels`, `Tasks` | Frozen cycles with company-scoped submission keys, workflow revision IDs, level settings, task decisions and progress |
| `AuditEvents` | Append-only workflow and execution history with correlation IDs and UTC timestamps |
| `OutboxMessages` | Terminal outcome, retry time, lease token and expiry, attempt count, and acknowledgment time |

| Permission | Scope |
| --- | --- |
| `approvals.workflows.read` and `approvals.workflows.manage` | Organization scope in the workflow company |
| `approvals.inbox.read` | Own or Organization scope in each selected company. Results still include only the viewer’s assigned tasks. |
| `approvals.tasks.decide` | Own or Organization scope in the explicit write company, with current eligibility and task ownership |
| `approvals.requests.cancel` | Own scope for the applicant or Organization scope for company administrators using the internal service |

Approvals uses Organization contracts for eligible company employments, department and time-zone facts. Person IDs are used internally to recognize the same person across employments. Applicant and approver labels in the portal contain only the display name and company employee number. Organization profile permissions remain separate.

## Workflow and execution rules

Workflow dates are inclusive in the company time zone. An open end date has no expiry. Routing selects Employee coverage before Department before All Employees. The latter two use current eligibility and department assignment. Overlapping effective dates and intersecting coverage at the same priority block activation. Runtime ambiguity fails closed.

Edits create a new version and retire the prior revision for future routing. Submitted requests retain their revision, levels and approvers. Sequential requests activate one level at a time. Parallel requests activate all levels. Any One closes remaining tasks after one approval, while All Required waits for all assigned tasks. A valid rejection with a comment ends the request. Authorized cancellation closes unfinished work and retains prior decisions. An unavailable approver leaves the cycle pending and the request state reports blocked levels.

## Verification coverage

| Area | Automated evidence |
| --- | --- |
| Company isolation, scoped management, assigned visibility and private lookup limits | API tests cover Own-scope inbox reads across two linked company employments, single-company decisions, unrelated requests and exposure of public labels only. The workflow tests cover scoped management and reject cross-company references. |
| Effective dates, overlapping coverage, snapshots, and self-approval | Routing tests cover the company date boundary, inclusive ends, current assignments, overlap, legacy ambiguity and unchanged snapshots after editing. Domain tests cover matching the same person across employments and rejecting empty levels. |
| Sequential and parallel execution, Any One and All Required | Domain and SQL Server tests cover both modes and completion rules, current eligibility, unavailable work, exact duplicate submissions and decisions, cancellation and rollback after a failed save. |
| Consumer integration and reliable delivery | The fake consumer verifies submit, status, cancel, all terminal outcomes, a lost acknowledgment, competing workers, lease expiry, and idempotent redelivery. Its result and receipt commit in the test consumer’s own transaction. |
| Portal | Focused tests cover workflow configuration and preview, inbox history, request details, write-company selection, rejection confirmation, and empty and forbidden states. |

## First consuming module

Persist an authorized source intent before calling Approvals. Use the same source identifiers and submission key to recover a lost response. On terminal delivery, apply the result and record the event receipt in one consumer transaction. Match the delivery to the saved cycle before writing. Approval completion remains visible while the consumer result is awaiting acknowledgment.

```csharp
var cycle = new ApprovalSourceCycle(companyId, "LEAVE", sourceRecordId, applicantEmployeeId, savedSubmissionKey);
var existing = await approvals.GetStatusAsync(cycle, cancellationToken);
if (existing is null)
{
    var submitted = await approvals.SubmitAsync(
        new ApprovalSubmission(cycle.CompanyId, cycle.ApplicationTypeCode, cycle.SourceRecordId,
            cycle.ApplicantEmployeeId, cycle.SubmissionKey),
        cancellationToken);
    // Persist submitted.Request.RequestId against the saved source intent.
}
```

The caller must register its source adapter, outcome handler and recovery. Leave is the first registered consumer and uses this pattern. Its integration with Approvals was verified in API tests and in disposable SQL Server tests. See the [consumer integration contract](APPROVALS_INTEGRATION.md), [Leave management](LEAVE_MANAGEMENT.md) and [portal inbox guide](APPROVALS_INBOX.md).

## Windows CMD verification

Run these commands from the backend checkout. The SQL Server test group uses disposable LocalDB databases.

```cmd
cd /d C:\Development\HrisSys
dotnet build HrisSys.slnx -c Release
dotnet test HrisSys.slnx -c Release --no-build --filter "Category!=SqlServer"
dotnet test tests\HrisSys.IntegrationTests -c Release --no-build --filter "Category=SqlServer"
dotnet ef migrations has-pending-model-changes -c ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api
if not exist artifacts mkdir artifacts
dotnet ef migrations script --idempotent -c ApprovalsDbContext -p src\Modules\Approvals\Approvals.Infrastructure -s src\HrisSys.Api -o artifacts\approvals-upgrade.sql
```

Generate and review all context scripts in [migration and database setup](FRESH_MIGRATION_AND_DATABASE_SETUP.md). During a planned deployment, run `dotnet run --project src\HrisSys.DatabaseSetup -- --reference-only` against the approved target to apply migrations, synchronize permissions and restore missing navigation entries.

```cmd
cd /d C:\Development\HrisSys\ui_hris
npm run lint
npm test -- --maxWorkers=2
npm run build
```
