# Scheduling

## Shift definitions

Company administrators manage shift definitions in **Administration → Shift Definitions**. The API uses `/api/scheduling/shifts` and the Organization-scope permissions `scheduling.shifts.read` and `scheduling.shifts.manage`. Every request selects a single company and writes require the explicit write company.

A shift has an explicit end-day offset of zero or one and is shorter than 24 hours. Breaks are measured in elapsed wall-clock minutes from the local start. Paid breaks count toward expected minutes. Unpaid breaks are deducted. Overlapping breaks and breaks outside the shift are rejected. Editing or deactivating a shift creates a revision under the same stable shift ID. Existing revision IDs remain available for schedule snapshots.

A work date is the company-local date on which a shift starts. Dated previews resolve the start, end and break endpoints using the company's time zone. An ambiguous or nonexistent endpoint fails validation. A shift spanning a time-zone offset change uses actual elapsed minutes in a dated preview.

DatabaseSetup applies the additive Scheduling migrations after Leave. Use Windows CMD from the backend checkout for model verification and setup against your intended target.

```cmd
dotnet ef migrations has-pending-model-changes -c SchedulingDbContext -p src\Modules\Scheduling\Scheduling.Infrastructure -s src\HrisSys.Api
dotnet run --project src\HrisSys.DatabaseSetup\HrisSys.DatabaseSetup.csproj -- --reference-only
```
