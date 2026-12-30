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
| 0 · Architecture and baseline | Contract inspection complete. Backend baseline passed. Frontend baseline failed, so Phase 1 is blocked. |

## Baseline

- API baseline `66af0cb9c426069e08835386f3f42b10d1c557e9` passed `dotnet test HrisSys.slnx -c Release` with 274 tests (62 unit, 2 architecture, 121 integration, and 89 API).
- UI started at `2603a6cd33b3728a257d9b0f989c5a07feb85979` with existing local changes. Those changes were independently committed and pushed as `0093020b3345f9a9f95a9abd821d3174cff102ce` during inspection. The first `npm test -- --maxWorkers=2` run had 184 passing tests and one Employee Directory failure. The failing test passed by itself on both commits. The full retry at `0093020` had 182 passing tests and three failures in the Employee Directory, sidebar logo, and Positions tests.
