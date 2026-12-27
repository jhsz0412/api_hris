# Multi-company boundaries

## Ownership and compatibility

The default company has ID `11111111-1111-1111-1111-111111111111`. Existing employee IDs remain company employment IDs, preserving Identity links and existing document/history URLs. A person identity links employment records across companies; an employee ID must never be treated as a global person ID by new integrations.

Company-owned records include departments, positions, department-position assignments, employment classifications and transitions, locations, separation reasons, document types, employment records, profile extensions, documents and employment histories. Business codes are unique within a company. References between these records must have matching company ownership. Shared metadata includes permission definitions, navigation definitions and genuinely universal personal lookup values.

Personal/profile data attached to an employment remains company-owned. A link to the same person is not authorization to read another employment's private fields, photos, documents or history. Existing private/identifier/document permissions continue to apply in addition to company access. Shared identity fields must only be updated through the explicitly authorized person workflow; copying employment must not copy private profile collections or documents.

## Access

Single-company business requests carry `X-Company-Id`. Read requests may send a comma-separated `X-Company-Ids` list for the selected data scope; the server validates every ID as active and authorized for the principal before building the EF query filters. A missing, invalid, inactive or unauthorized selection denies access. Authentication, recovery and company discovery remain bootstrap operations.

Membership alone is insufficient: each requested operation also needs its existing permission in every selected company. Own, Team, Department and Organization scopes are bounded by company, including each company's linked employee for Own and Team scopes. Legacy Organization grants map to the default company; they do not become group grants. Human and service principals have company membership and company-scoped grants. Writes accept one explicit `X-Company-Id`; multi-company reads never widen write access.

`identity.group.read` and `identity.group.write` are explicit oversight permissions. They are included in the 34 initial permissions and granted to the System Administrator role by default, giving the bootstrap administrator full system access across active companies; other roles receive them only when explicitly assigned. Read authority does not imply write authority. Group oversight requires an active organization-scoped grant and expands known system read/manage actions in each selected active company. Shared Navigation mutation requires group write plus the navigation operation permission; previews and shared audit require group read plus their operation permission. The current navigation tree uses the union of permission codes in the selected companies, subject to the same `/api/users/me` visibility caveat below.

`/api/users/me` currently reports the union of permission codes across the selected companies. The portal uses that list for menu visibility and control hints, while API policies require a permission in every selected company for combined operations. A permission present in only some selected companies can therefore leave a menu item or control visible even though the request is denied. Treat the server response as authoritative; the account permission summary does not represent the intersection required by combined requests.

Company, membership, employment and grant changes are checked again on subsequent authenticated requests. Company deactivation prevents business access while retaining historical records. Referenced companies cannot be deleted.

## Employment and history

Employment creation across companies must identify the shared person and target company explicitly. Transfers require authority in both companies and a single transaction closing the source and creating the destination. Existing `EmployeeAssignment` and employment history remain the authoritative histories; new workflows must not create a second competing movement log. Company labels and employment IDs are required when presenting concurrent work.

Effective dates are calendar dates. Assignment overlap and primary-assignment constraints are validated by the employment services. Historical records retain their original company ownership after transfer; destination access alone never grants access to source history or documents.

## Frontend

The portal ([ui_hris/README.md](../ui_hris/README.md)) provides a checkbox selector backed by `GET /api/companies/available`, Select All and Clear All actions, persisted selection, and a separate write-company choice when multiple companies are selected. Selection changes abort in-flight requests, clear cached company data and discard late responses. Company management at `/organization/companies` supports PNG/JPEG logo replacement and removal. Logo content is served only by an authenticated endpoint and stored in the same private file storage folder as employee documents, configured by `Documents:StoragePath`.

## Migration

Use [migration and setup instructions](FRESH_MIGRATION_AND_DATABASE_SETUP.md). The additive `AddCompanyLogoUrl` migration adds nullable company logo storage metadata and preserves existing IDs. Apply it through the existing setup procedure before deploying the API. Default-company backfill and reference setup are repeatable. Fresh setup seeds one minimal default organization: company `DEFAULT`, department `ADMIN` (Administration), position `MANAGER` (Manager), employee `ADMIN-001` (System Administrator), one System Administrator role and one administrator user connected to that employee. Existing databases retain any additional departments, positions or employees already present because seeding does not delete records. New company creation does not move or share another company's departments, classifications or employees. Configure the new company's organization records before creating employment there.

## Future modules

Payroll, statutory, benefits and reporting remain scaffolds; this change does not calculate payroll or implement a compliance engine. Every future company-owned aggregate, job, export, cache entry, ledger and report must carry `CompanyId`. Employment-specific records also require the company employment ID, with a matching-company foreign key where possible. Shared person IDs are never a substitute for employment ownership.

Currency, country and time zone are company configuration foundations, not statutory eligibility or payroll rules. Background jobs must use an explicitly authorized company context, and consolidated reports require explicit group read permission. Cross-company writes need explicit group write authority and per-company validation. Do not bypass company filters merely because a process runs without an HTTP request.
