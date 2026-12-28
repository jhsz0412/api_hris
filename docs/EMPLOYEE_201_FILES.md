# Employee 201 and Employee Files

## Phase 0 audit and ownership

The enhancement reuses the existing Organization employee workspace and `OrganizationDbContext`; it does not add another Employee 201 or Employee Files module, context, employee record, document table, upload service, or menu group.

| Record | Authoritative owner | Existing integration |
| --- | --- | --- |
| Employee identity, employment attributes, 201 personal data and assignment history | Organization | Employee directory, profile and employment APIs |
| Standalone uploaded employee documents, document types, files and versions | Organization Employee Files | Employee-scoped document APIs and private storage |
| Employment contracts and contract versions | Personnel Management | Existing contract query and management APIs |
| Employee movements | Personnel Management | Existing movement query and management APIs |
| Disciplinary case history | Employee Relations | Existing permission-checked employee history projection |

The existing Employee Profile route remains the Employee 201 workspace. Its Documents and Requirements tabs use Organization-owned document and completeness APIs. Contracts, Movements and Relations tabs query their owning modules using employee and company filters; source records and binaries are not copied. Contracts and Movements also show authorized attachment metadata from their existing source APIs in the same tabs, with navigation back to the owning management view. Source modules retain edits and lifecycle, and each tab is visible only with its source read permission; every attachment metadata request also uses the source API's read authorization and company scope. Source queries require a single selected company; with multiple or no companies selected, the view requests an explicit single-company selection instead of combining scopes.

The Employee 201 Overview also summarizes configured document requirements into needs-action, pending-verification, expiring and expired counts, with a direct link to Requirements. The summary is shown only when the caller has document access and the scoped completeness projection grants document access; it reuses the existing requirements projection and creates no duplicate compliance records.

## Reused and enhanced behavior

- Existing employee and document identifiers, permissions, company scoping, audit hooks, row-version checks, upload validation, private storage, preview/download, archive/restore and document version history are retained.
- The profile gains derived document-requirement visibility and source-backed Contracts, Movements and authorized Relations history tabs. No source-owned records are duplicated.
- Contract and movement attachment names, content types, sizes and upload dates are discovered inline from Personnel Management's existing attachment endpoints. No attachment entity, file bytes, storage path or lifecycle operation is copied into Employee Files; opening the source management page remains the editing path.
- The legacy document `DELETE` endpoint is retained for compatibility but now archives the record using its row version. It no longer deletes the record, version rows or stored files. The UI exposes Archive/Restore rather than destructive deletion.
- Existing document types remain authoritative, and the seeded Personal Data Sheet requirement remains the only default required type. No new default mandatory types were introduced.
- Existing document types now have configurable categories, required expiration dates, validity-period policy values, allowed file extensions and optional per-type size limits. Upload, replacement and metadata updates enforce those settings on the server; the existing frontend editor gives matching feedback.
- The additive `AddEmployeeDocumentTypePolicies` migration backfills categories for known seeded types and leaves custom types in the `OTHER` category. It does not rewrite document identifiers, files or requirement flags.
- Employee Files captures issue date, issuing authority and remarks. When an issue date and configured validity period are present, the server calculates expiration unless an explicit expiration date is supplied.
- New file versions store a SHA-256 checksum. A matching active or archived version for the same employee and document type triggers an explicit confirmation before another copy can be created; intentional separate records and versions remain supported.
- `AddEmployeeDocumentMetadata` and `AddEmployeeDocumentVersionChecksum` are additive migrations. Existing metadata stays null, and physical files are not scanned or moved to backfill checksums.
- New submissions and replacement versions enter `Pending` verification. Authorized reviewers can mark them `Verified`, `Rejected` or `NeedsCorrection`; rejection/correction requires a reason, and a replacement records a resubmission while preserving prior decisions.
- Verification uses the existing document workflow, `employees.documents.verify`, company/employee scope checks, uploader and subject self-review checks, row-version concurrency, and an append-only decision history. Only users with verification scope receive decision reasons; general document readers see statuses and history events without the reasons.
- Existing document rows retain the database default `Verified`. The additive `AddEmployeeDocumentVerification` migration adds that status and a company-owned history table; it does not change existing files or identifiers. Verification is document compliance review, not a separate centralized approval workflow.
- Required document types can now be scoped by department, position, employment type and employment status; configured filters are combined, and current employee attributes determine coverage dynamically. The existing Employee 201 Requirements tab derives Upcoming, GracePeriod, Overdue, Missing, PendingVerification, Rejected, NeedsCorrection, Compliant, Expiring, Expired and Exempt states from the existing documents and employment record.
- Requirement deadlines are anchored to the employee's current employment start date, with an inclusive grace-period end date. Authorized users with `employees.documents.requirements.manage` can grant reasoned, optionally expiring exemptions and revoke them; exemption actor, timestamps and row versions are retained. New exemptions can be granted after an earlier exemption expires or is revoked.
- The additive `AddEmployeeDocumentRequirementCompliance` migration adds requirement scope/deadline policy fields and exemption history; legacy required flags and document records are preserved. Existing requirements with no scope remain applicable to all eligible employees, and no additional default mandatory types are introduced.
- Each document type can configure its expiration reminder window from 0 to 3650 days before expiry; existing and new types default to 30 days. Employee Files expiration flags and the Employee 201 compliance projection calculate against the owning company's configured time zone.
- The existing Employee Files view provides local-date Expiring soon and Expired filters and counts for verified active records. Renewal uses the existing Replace action, which creates a new version, retains prior files/history, and sends the replacement through document verification. Requirements and document statuses refresh from the source records; no duplicate reminder records are persisted.
- No notification implementation exists in the Notifications module, so reminders are shown in the existing Employee Files view rather than sent as email or push notifications. The additive `AddEmployeeDocumentExpirationReminderDays` migration adds the reminder-period policy with a 30-day default; it does not alter existing expiration dates or files.
- Employee self-service reuses Organization Employee Files and its existing document UI at `/organization/me`, linked from My Account. The `employees.documents.self.read` and `employees.documents.self.manage` permissions protect dedicated APIs; employee identity is derived from the authenticated access context and constrained to the selected company's employee scope, with no caller-supplied employee ID.
- Document types require an explicit `AllowsEmployeeSelfService` opt-in, false for existing and new types. Self-service exposes only opted-in documents and requirements, hides company-wide document counts and verification reasons, and excludes archived records. The additive `AddEmployeeDocumentSelfService` migration adds the policy without changing existing document rows or files.
- Employees may upload opted-in document types, view verification results/history and requirements, and replace rejected/correction-requested files or verified documents that are expired/within the reminder window. Existing duplicate-hash checks, file validation, row-version concurrency, storage cleanup and verification history are reused. Self-service cannot edit metadata, archive files, grant exemptions or verify documents.
- No production database was modified. Generate and review the Organization migration SQL and apply it through the normal DatabaseSetup process during a planned deployment.

## Data reconciliation

No record or file was merged, moved or removed. A reliable duplicate scan requires read access to the target database and private storage inventory; neither was run as part of this code-only change. Ambiguous matches must be reviewed by an authorized data owner before any reconciliation.

## Phase 10 verification

- The Organization EF model has no pending changes relative to its migration snapshot. The self-service migration SQL was generated and reviewed; it adds only the default-false `AllowsEmployeeSelfService` column. No production migration was applied.
- Frontend production build and lint pass; the complete frontend suite passes (155 tests).
- Focused Employee Document API tests pass (5/5), the scoped Identity authorization regression test passes (1/1), and the end-to-end Organization profile/completeness integration test now verifies that pending documents do not count as compliant (1/1).
- The full backend suite reports 74 passed and 6 failed. All six failures are in unrelated `LeavePolicyApiTests`: their hard-coded access tokens expire at 14:00, before the test run's 14:15 clock. They fail during login before exercising the tests; no Leave code or tests were changed.
- No production database or private file inventory was read. Duplicate records/files were not merged, deleted or reconciled; ambiguous matches require an authorized data-owner review.

## Remaining limitations

- Requirement due dates use current employment start date as the policy anchor; confirm this policy assumption before deployment. Expiration reminders are in-page only; there is no notification delivery or scheduled reminder job.
- A general confidentiality classification and stricter read permissions for medical and government documents are not implemented. `AllowsEmployeeSelfService` is a per-type publication/submission decision; administrators must leave it disabled for confidential and internal-only types.
- Legacy file versions have no checksum until they are replaced; no automatic cross-record merges or historical-file deduplication was attempted.
- Expiration reminder periods are configurable per document type and use the owning company's local date. Reminder delivery remains in-page; email, push and scheduled notification delivery are not configured.
- Employee Relations integration is limited to the existing permission-checked case-history projection; source evidence, notices, explanations and decisions are not surfaced or copied into Employee 201.
- Incident attachments and investigation evidence are intentionally not discovered: the available contracts do not establish a released/authorized employee-document projection, and exposing their source records would risk leaking unreleased evidence or confidential investigation information. NTE and Notice of Decision currently have no separate source-owned binary document records to project.
- Source data remains company-owned and is queried only for the explicitly selected company. The Employee 201 workspace does not aggregate prior-company records after an intercompany transfer; users must select the historical company and have its source read permission. Cross-company employee-to-source linking remains limited by the existing source contracts.
- Existing upload scanning is the configured signature scanner, not an external quarantine or malware-scanning service.
- No production database or migration was applied.

These are verified implementation gaps, not completed or simulated integrations.
