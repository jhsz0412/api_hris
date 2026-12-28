# Approval Workflows and Approval Inbox

**Workspace → Approval Management → Approval Workflows** manages the company selected for changes. With multiple companies selected for reading, choose the write company in the company selector. Drafts support application type, sequential or parallel mode, maximum levels, completion rules, self-approval, named approvers, coverage and effective dates. The form shows the current activation state. Save a draft or revision before using the separate activation control. The route preview uses a selected employee and business date. Types without a consumer are labeled as future integrations.

**Workspace → Approval Management → Approval Inbox** lists pending assignments and recorded decisions across the selected companies. Opening a request scopes the read to the task’s company. The detail shows the frozen workflow revision, progress, blocked levels, your own decision comments and the request audit timeline. Applicant and approver labels contain only their names and company employee numbers. The inbox does not grant access to Organization employee profiles or source module records.

Approval and rejection require confirmation. Rejection requires a nonblank reason. The selected write company must match the task company. Decisions recheck the acting employment, permission, current eligibility and assignment ownership.

| Operation | Permission |
| --- | --- |
| Read workflow list, details, options and route preview | `approvals.workflows.read` in Organization scope |
| Create, revise, activate, deactivate or archive a workflow | `approvals.workflows.manage` in Organization scope |
| Read pending assignments, decision history and an assigned request | `approvals.inbox.read` in Own or Organization scope for every selected read company |
| Decide an assigned pending task | `approvals.tasks.decide` in Own or Organization scope in the explicit write company |

An Organization-scope inbox grant still restricts visibility to the viewer’s own assignments. The list uses the active company employment linked to the sign-in account in each selected company. Rerun the normal DatabaseSetup synchronization after deployment to register **Approval Inbox** and its permission.

| Endpoint | Use |
| --- | --- |
| `GET /api/approvals/inbox?history=false&offset=0&limit=25` | Assigned pending tasks. Use `history=true` for recorded approvals and rejections. |
| `GET /api/approvals/inbox/{companyId}/{requestId}` | Assigned request detail, including progress and audit timeline. Send only the matching read company. |
| `POST /api/approvals/inbox/{companyId}/{requestId}/tasks/{taskId}/decision` | Send `decision` as 1 for approval or 2 for rejection, plus a `comment` for rejection. Send the matching explicit write company. |

Application submission remains internal. An installation without consuming modules can configure and preview workflows and will show an empty inbox until an authorized integration creates requests.
