# Approvals consumer integration

Application modules use the internal `IApprovalConsumerService`. The consumer owns its source record, eligibility rules, and application of the terminal result. Approvals owns workflow selection, snapshots, tasks and decisions. Leave registers `LEAVE` and Scheduling registers `CHANGE_SCHEDULE` with an authorized source adapter, outcome handler and recovery worker. Overtime and Official Business are available for workflow configuration. [Leave management](LEAVE_MANAGEMENT.md) · [Scheduling](SCHEDULING.md)

| Operation | Consumer contract |
| --- | --- |
| `SubmitAsync(ApprovalSubmission)` | Sends company ID, registered application type code, source record ID, applicant employment ID, a stable submission key and optional correlation ID. Returns the request ID and selected revision. |
| `GetStatusAsync(ApprovalSourceCycle)` | Looks up the exact authorized source cycle by the same identifiers. Returns null when creation has not committed. A key that names another source or applicant conflicts. |
| `CancelAsync(ApprovalSourceCycle)` | Requires the source adapter to authorize cancellation. Cancels pending work, closes unfinished tasks and retains earlier decisions. An authorized repeat returns the cancelled cycle. An approved or rejected cycle cannot be cancelled. |
| `IApprovalOutcomeHandler.ApplyAsync(ApprovalOutcomeV1)` | Receives Approved, Rejected or Cancelled with an event ID, company, type code, applicant employment, source record, request, submission key and UTC occurrence time. |

## Coordinate source submission

1. In the consumer's transaction, validate the source and persist the submission intent with a unique submission key and the original applicant employment and company IDs. Commit that transaction before calling Approvals. Keep the intent retryable until a receipt is recorded.
2. Call Approvals using the persisted intent. Approvals verifies the source through the owning adapter and commits its request, levels, tasks and audit together. The adapter performs authorized reads of the committed source. Calling while holding a source write transaction can prevent the adapter from seeing it.
3. Persist the returned request ID against that intent in a new source transaction. If the call or receipt write is interrupted, recover via `GetStatusAsync` or retry `SubmitAsync` with the identical key and identifiers. Never allocate a fresh key for a transient failure. There is no shared transaction across modules.
4. After rejection or cancellation, the consumer can validate resubmission and persist a new intent with a new key. Keep previous cycles. A pending or approved cycle prevents opening another for the same source.

## Apply an outcome

The decision or cancellation transaction writes the terminal outcome to the Approvals outbox. The worker leases due messages, calls the matching registered handler, and records acknowledgment after that handler succeeds. A failed call retries with bounded exponential backoff. An interrupted worker leaves a lease that expires. Delivery is at least once. Two workers can recover the same event after lease expiry, and an acknowledgment can be lost after source changes commit.

In the consumer's transaction, verify company, application type, source ID, applicant employment, request ID when present, and submission key against the saved intent. Use a unique receipt keyed by company and event ID. Apply the result and persist the receipt in that transaction. A duplicate receipt means the handler should return success without repeating the change. Use the saved intent key to correlate an outcome that arrives before a request ID receipt. An older cycle's event must never overwrite a newer cycle.

Approval completion and source application have separate statuses. A terminal approval is `AwaitingConsumer` until the handler acknowledges a committed source update, and `Applied` afterward. `NotRecorded` covers older terminal records with no outbox row. A missing handler leaves the message pending. Approvals never executes payroll or changes employment records.

The test-only consumer verifies receipt recovery, all three outcomes, a lost acknowledgment and idempotent redelivery. Leave uses the same contract and was exercised against the real Approvals module on disposable SQL Server.

## Registry verification

Recruitment registers `MANPOWER_REQUEST`, `FINAL_CANDIDATE_SELECTION`, and `RECRUITMENT_JOB_OFFER` as available consumers. Workflow options report the effective consumer registrations. The SQL Server migration test compares all seeded application type IDs, codes, names, and owning modules with the domain registry and checks the persisted enabled and availability defaults.
