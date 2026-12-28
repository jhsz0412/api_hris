# Approvals Phase 2

See [Approvals Phase 3](APPROVALS_PHASE_3.md) for internal execution and cancellation services.

Open **Workspace → Approval Management → Approval Workflows** after selecting one company. Apply the reviewed Approvals migrations and run DatabaseSetup in the target environment to synchronize the permission registry and menu. Setup preserves existing Navigation configuration and registers the new entries idempotently.

Use `approvals.workflows.read` to list workflows, view details, load picker options or preview routes. Use `approvals.workflows.manage` to create, revise, activate, deactivate or archive workflows. Both permissions require an Organization scope in the selected company. Grant read and manage together to portal administrators. Existing group oversight follows the application’s standard scoping rules.

## Configure and preview a workflow

1. Create a draft for an enabled application type. Choose sequential or parallel approval, a maximum level count, a coverage mode and an inclusive effective date range. Leave the end date blank for no expiry.
2. Add consecutive levels starting at 1. Each level needs named eligible company employments and an Any One or All Required rule. Leave self-approval off unless that level requires an exception.
3. Activate the draft. The server revalidates eligibility and checks all overlapping effective date ranges at the same coverage priority. For Employees and Departments, shared selected IDs conflict. Any two overlapping All Employees workflows of the same application type conflict. These checks account for future employees and transfers into a department.
4. Preview with an employee, application type and optional business date. The default date is today in the company time zone. The response shows the winning workflow version and resolved approvers by level. Preview uses the employee’s effective primary assignment when available, the employment’s current department as a fallback, and the employment’s current status and recorded start/separation dates. Preview creates no request, tasks or outcome message.

Employee coverage outranks Department coverage, which outranks All Employees. Two matches at the highest priority fail closed. An ineligible applicant, missing workflow, missing or ineligible approver, or level left empty by the self-approval rule blocks the route. Registry entries for Overtime, Leave, Official Business and Change Schedule support configuration and preview. Their submission integrations remain unavailable.

## API

Send one company via `X-Company-Id`. For reads, a one-item `X-Company-Ids` header also works with the existing company selector. Paths below are relative to `/api/approvals/workflows`.

| Method and path | Result |
| --- | --- |
| `GET /` | Latest revision of each non-archived workflow |
| `GET /{id}` | Workflow details, coverage IDs, levels and base64 `rowVersion` |
| `GET /options` | Registered types, eligible employee choices, active department choices and company business date |
| `GET /route-preview?applicationTypeCode=OVERTIME&applicantEmployeeId={id}&businessDate=2026-12-27` | Matched revision, business date and resolved approvers. The business date is optional. |
| `POST /` | Create an inactive draft |
| `PUT /{id}` | Create the next revision, preserving the stable workflow ID and current activation state |
| `PUT /{id}/status` | Set `isActive` with the latest `rowVersion` |
| `DELETE /{id}?rowVersion={base64}` | Archive the current revision. URL-encode the token. |

A workflow’s code and application type are fixed after creation. Revisions retire their predecessors and retain referenced history. Archive removes a workflow from management lists and routing and reserves its code. Stale edits and same-priority overlap return 409. The serializable write transaction prevents overlapping configurations from both becoming active during concurrent writes.

The additive `AddWorkflowManagement` migration assigns existing revisions a stable workflow key using their company, application type and code. It preserves each revision’s existing primary key, so submitted requests keep their original references. Configuration changes append typed audit events. Approval submission and decision endpoints, task inboxes, consuming-module integrations and outbox delivery remain outside this phase.
