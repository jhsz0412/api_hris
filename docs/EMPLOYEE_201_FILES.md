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

The existing Employee Profile route remains the Employee 201 workspace. Its Documents and Requirements tabs use Organization-owned document and completeness APIs. Contracts, Movements and Relations tabs query their owning modules using employee and company filters; source records and binaries are not copied. Source modules retain edits and lifecycle, and each tab is visible only with its source read permission. Source queries require a single selected company; with multiple or no companies selected, the view requests an explicit single-company selection instead of combining scopes.

## Reused and enhanced behavior

- Existing employee and document identifiers, permissions, company scoping, audit hooks, row-version checks, upload validation, private storage, preview/download, archive/restore and document version history are retained.
- The profile gains derived document-requirement visibility and source-backed Contracts, Movements and authorized Relations history tabs. No source-owned records are duplicated.
- The legacy document `DELETE` endpoint is retained for compatibility but now archives the record using its row version. It no longer deletes the record, version rows or stored files. The UI exposes Archive/Restore rather than destructive deletion.
- Existing document types remain authoritative, and the seeded Personal Data Sheet requirement remains the only default required type. No new default mandatory types were introduced.
- No schema or migration change was needed.

## Data reconciliation

No record or file was merged, moved or removed. A reliable duplicate scan requires read access to the target database and private storage inventory; neither was run as part of this code-only change. Ambiguous matches must be reviewed by an authorized data owner before any reconciliation.

## Remaining limitations

- Document types support a required flag, and the existing completeness query reports missing configured types, but requirements are not targeted by department, position, employment type or status; there are no grace periods or exemptions.
- Document metadata does not yet include issuing authority, issue date, confidentiality classification or a verifier/rejection history. Verification and correction/resubmission workflows are not implemented.
- Expiration warnings use the existing fixed 30-day UTC calculation; company-local reminder policies and renewal notifications are not configured.
- Employee-scoped self-service document access and uploads are not implemented.
- Employee Relations integration is limited to the existing permission-checked case-history projection; source evidence, notices, explanations and decisions are not surfaced or copied into Employee 201.
- Existing upload scanning is the configured signature scanner, not an external quarantine or malware-scanning service.
- No production database or migration was applied.

These are verified implementation gaps, not completed or simulated integrations.
