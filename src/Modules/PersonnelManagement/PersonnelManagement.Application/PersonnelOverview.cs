using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed record OrganizationHistoryItem(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    Guid DepartmentId,
    string DepartmentName,
    string SourceCategory,
    string EventType,
    DateOnly EffectiveDate,
    DateOnly? EndDate,
    string Title,
    string Details,
    DateTime RecordedAtUtc,
    Guid? PersonnelActionId);

public interface IPersonnelHistoryReader
{
    Task<OrganizationHistoryItem[]> ReadOrganizationHistoryAsync(Guid[] companyIds, Guid? employeeId, Guid? departmentId,
        DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Dictionary<(Guid CompanyId, Guid EmployeeId), (Guid DepartmentId, string DepartmentName, string EmployeeNumber, string EmployeeName)>> EmployeeContextAsync(
        Guid[] companyIds, CancellationToken ct);
    Task<Dictionary<Guid, string>> CompanyNamesAsync(Guid[] companyIds, CancellationToken ct);
}

public sealed record PersonnelOverviewFilter(
    int WithinDays = 30,
    Guid? DepartmentId = null,
    Guid? ContractTypeId = null,
    Guid? MovementTypeId = null,
    DateOnly? From = null,
    DateOnly? To = null,
    bool IncludeGroupCompanies = false);

public sealed record PersonnelOverviewExpiringItem(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    string ContractNumber,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string ContractTypeName,
    DateOnly EndDate,
    int DaysRemaining);

public sealed record PersonnelOverviewActivityItem(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    string Kind,
    string ReferenceNumber,
    string EmployeeName,
    string Status,
    DateOnly EffectiveDate,
    DateTime RecordedAtUtc);

public sealed record PersonnelOverviewResponse(
    int ActiveContractsCount,
    int UpcomingExpirationsCount,
    int ExpiredContractsCount,
    int PendingContractApprovalsCount,
    int PendingMovementApprovalsCount,
    int ScheduledMovementsCount,
    int CompletedMovementsCount,
    int FailedMovementsCount,
    bool IsGroupSummary,
    Guid[] CompanyIds,
    PersonnelOverviewExpiringItem[] UpcomingExpirations,
    PersonnelOverviewActivityItem[] PendingApprovals,
    PersonnelOverviewActivityItem[] ExecutionFailures,
    PersonnelOverviewActivityItem[] RecentActivity);

public sealed record EmploymentHistoryFilter(
    Guid? EmployeeId = null,
    Guid? DepartmentId = null,
    string? Source = null,
    DateOnly? From = null,
    DateOnly? To = null);

public sealed record EmploymentHistoryEntry(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    Guid? DepartmentId,
    string? DepartmentName,
    string Source,
    string EventType,
    DateOnly EffectiveDate,
    DateOnly? EndDate,
    string Title,
    string Details,
    DateTime RecordedAtUtc);

public sealed class PersonnelOverviewService(
    IPersonnelAccess access,
    IEmploymentContractRepository contracts,
    IEmployeeMovementRepository movements,
    IPersonnelReferenceRepository references,
    IPersonnelHistoryReader historyReader)
{
    public async Task<PersonnelOverviewResponse> OverviewAsync(PersonnelOverviewFilter filter, CancellationToken ct)
    {
        if (filter.WithinDays is < 1 or > 365)
            throw new ArgumentException("Expiration window must be between 1 and 365 days.");
        if (filter.From > filter.To)
            throw new ArgumentException("Date range is invalid.");

        var companyIds = access.RequireReadCompanies(PersonnelManagementPermissions.OverviewRead, filter.IncludeGroupCompanies);
        var companyNames = await historyReader.CompanyNamesAsync(companyIds, ct);
        var empMap = await historyReader.EmployeeContextAsync(companyIds, ct);

        var allContracts = new List<EmploymentContract>();
        var allMovements = new List<EmployeeMovement>();
        var contractTypes = new Dictionary<Guid, string>();
        var movementTypes = new Dictionary<Guid, string>();
        var todayByCompany = new Dictionary<Guid, DateOnly>();

        foreach (var companyId in companyIds)
        {
            todayByCompany[companyId] = await contracts.TodayAsync(companyId, ct);
            allContracts.AddRange(await contracts.ListAsync(companyId, ct));
            allMovements.AddRange(await movements.ListAsync(companyId, ct));
            foreach (var ctItem in await references.ListContractTypesAsync(companyId, ct))
                contractTypes[ctItem.Id] = ctItem.Name;
            foreach (var mtItem in await references.ListMovementTypesAsync(companyId, ct))
                movementTypes[mtItem.Id] = mtItem.Name;
        }

        var filteredContracts = allContracts.Where(c =>
        {
            if (filter.ContractTypeId.HasValue && c.ContractTypeId != filter.ContractTypeId) return false;
            if (filter.From.HasValue && c.StartDate < filter.From) return false;
            if (filter.To.HasValue && c.StartDate > filter.To) return false;
            if (filter.DepartmentId.HasValue)
            {
                var deptId = c.DepartmentId ?? empMap.GetValueOrDefault((c.CompanyId, c.EmployeeId)).DepartmentId;
                if (deptId != filter.DepartmentId) return false;
            }
            return true;
        }).ToArray();

        var filteredMovements = allMovements.Where(m =>
        {
            if (filter.MovementTypeId.HasValue && m.MovementTypeId != filter.MovementTypeId) return false;
            if (filter.From.HasValue && m.EffectiveDate < filter.From) return false;
            if (filter.To.HasValue && m.EffectiveDate > filter.To) return false;
            if (filter.DepartmentId.HasValue)
            {
                var empDept = empMap.GetValueOrDefault((m.CompanyId, m.EmployeeId)).DepartmentId;
                var targetDept = m.Changes.FirstOrDefault(ch => ch.AttributeCode == "Department")?.NewValueId;
                if (empDept != filter.DepartmentId && targetDept != filter.DepartmentId) return false;
            }
            return true;
        }).ToArray();

        var activeContracts = filteredContracts.Where(c => c.Status == EmploymentContractStatus.Active).ToArray();
        var expiring = activeContracts
            .Where(c => c.EndDate.HasValue &&
                c.EndDate.Value >= todayByCompany[c.CompanyId] &&
                c.EndDate.Value <= todayByCompany[c.CompanyId].AddDays(filter.WithinDays))
            .OrderBy(c => c.EndDate)
            .Select(c =>
            {
                var emp = empMap.GetValueOrDefault((c.CompanyId, c.EmployeeId));
                var days = c.EndDate!.Value.DayNumber - todayByCompany[c.CompanyId].DayNumber;
                return new PersonnelOverviewExpiringItem(
                    c.Id, c.CompanyId, companyNames.GetValueOrDefault(c.CompanyId) ?? string.Empty,
                    c.ContractNumber, c.EmployeeId, emp.EmployeeNumber ?? string.Empty, emp.EmployeeName ?? string.Empty,
                    contractTypes.GetValueOrDefault(c.ContractTypeId) ?? string.Empty, c.EndDate.Value, days);
            }).ToArray();

        var expiredCount = filteredContracts.Count(c => c.Status == EmploymentContractStatus.Expired);
        var pendingContracts = filteredContracts.Where(c => c.Status == EmploymentContractStatus.PendingApproval).ToArray();
        var pendingMovements = filteredMovements.Where(m => m.Status == EmployeeMovementStatus.PendingApproval).ToArray();
        var scheduledCount = filteredMovements.Count(m => m.Status == EmployeeMovementStatus.Scheduled);
        var completedCount = filteredMovements.Count(m => m.Status == EmployeeMovementStatus.Completed);
        var failedMovements = filteredMovements.Where(m => m.Status == EmployeeMovementStatus.ExecutionFailed).ToArray();

        var pendingList = pendingContracts.Select(c => ToActivity(c, companyNames, empMap))
            .Concat(pendingMovements.Select(m => ToActivity(m, companyNames, empMap)))
            .OrderByDescending(x => x.RecordedAtUtc)
            .Take(20)
            .ToArray();

        var failureList = failedMovements
            .Select(m => ToActivity(m, companyNames, empMap))
            .OrderByDescending(x => x.RecordedAtUtc)
            .Take(20)
            .ToArray();

        var recent = filteredContracts.Select(c => ToActivity(c, companyNames, empMap))
            .Concat(filteredMovements.Select(m => ToActivity(m, companyNames, empMap)))
            .OrderByDescending(x => x.RecordedAtUtc)
            .Take(15)
            .ToArray();

        return new(
            activeContracts.Length,
            expiring.Length,
            expiredCount,
            pendingContracts.Length,
            pendingMovements.Length,
            scheduledCount,
            completedCount,
            failedMovements.Length,
            filter.IncludeGroupCompanies,
            companyIds,
            expiring,
            pendingList,
            failureList,
            recent);
    }

    public async Task<EmploymentHistoryEntry[]> HistoryAsync(EmploymentHistoryFilter filter, CancellationToken ct)
    {
        if (filter.From > filter.To)
            throw new ArgumentException("Date range is invalid.");

        var companyId = access.RequireCompany(PersonnelManagementPermissions.HistoryRead, write: false).CompanyId;
        var companyNames = await historyReader.CompanyNamesAsync([companyId], ct);
        var companyName = companyNames.GetValueOrDefault(companyId) ?? string.Empty;
        var empMap = await historyReader.EmployeeContextAsync([companyId], ct);

        var entries = new List<EmploymentHistoryEntry>();

        if (filter.Source is null || filter.Source.Equals("Organization", StringComparison.OrdinalIgnoreCase))
        {
            var orgHistory = await historyReader.ReadOrganizationHistoryAsync([companyId], filter.EmployeeId,
                filter.DepartmentId, filter.From, filter.To, ct);
            entries.AddRange(orgHistory.Select(h => new EmploymentHistoryEntry(
                h.Id, h.CompanyId, h.CompanyName, h.EmployeeId, h.EmployeeNumber, h.EmployeeName,
                h.DepartmentId, h.DepartmentName, h.SourceCategory, h.EventType, h.EffectiveDate,
                h.EndDate, h.Title, h.Details, h.RecordedAtUtc)));
        }

        if (filter.Source is null || filter.Source.Equals("Contract", StringComparison.OrdinalIgnoreCase))
        {
            var contractTypes = (await references.ListContractTypesAsync(companyId, ct)).ToDictionary(t => t.Id, t => t.Name);
            var companyContracts = await contracts.ListAsync(companyId, ct);
            foreach (var c in companyContracts.Where(c =>
                c.Status is not (EmploymentContractStatus.Draft or EmploymentContractStatus.Cancelled or EmploymentContractStatus.Rejected) &&
                (!filter.EmployeeId.HasValue || c.EmployeeId == filter.EmployeeId) &&
                (!filter.From.HasValue || c.StartDate >= filter.From) &&
                (!filter.To.HasValue || c.StartDate <= filter.To)))
            {
                var emp = empMap.GetValueOrDefault((c.CompanyId, c.EmployeeId));
                var deptId = c.DepartmentId ?? emp.DepartmentId;
                if (filter.DepartmentId.HasValue && deptId != filter.DepartmentId) continue;

                entries.Add(new EmploymentHistoryEntry(
                    c.Id, c.CompanyId, companyName, c.EmployeeId, emp.EmployeeNumber ?? string.Empty,
                    emp.EmployeeName ?? string.Empty, deptId == Guid.Empty ? null : deptId, emp.DepartmentName,
                    "Contract", $"{c.Kind} Contract ({c.Status})", c.ActivatedDate ?? c.StartDate, c.EndDate,
                    $"{c.ContractNumber} · {contractTypes.GetValueOrDefault(c.ContractTypeId) ?? "Contract"}",
                    c.JobTitle ?? c.Remarks ?? c.Status.ToString(),
                    c.UpdatedAtUtc ?? c.CreatedAtUtc));
            }
        }

        if (filter.Source is null || filter.Source.Equals("Movement", StringComparison.OrdinalIgnoreCase))
        {
            var movementTypes = (await references.ListMovementTypesAsync(companyId, ct)).ToDictionary(t => t.Id, t => t.Name);
            var companyMovements = await movements.ListAsync(companyId, ct);
            foreach (var m in companyMovements.Where(m =>
                m.Status == EmployeeMovementStatus.Completed &&
                (!filter.EmployeeId.HasValue || m.EmployeeId == filter.EmployeeId) &&
                (!filter.From.HasValue || m.EffectiveDate >= filter.From) &&
                (!filter.To.HasValue || m.EffectiveDate <= filter.To)))
            {
                var emp = empMap.GetValueOrDefault((m.CompanyId, m.EmployeeId));
                if (filter.DepartmentId.HasValue && emp.DepartmentId != filter.DepartmentId &&
                    m.Changes.FirstOrDefault(ch => ch.AttributeCode == "Department")?.NewValueId != filter.DepartmentId)
                    continue;

                var diffSummary = string.Join("; ", m.Changes.Select(ch =>
                    $"{ch.AttributeCode}: {ch.PreviousDisplay ?? "—"} → {ch.NewDisplay ?? "—"}"));
                entries.Add(new EmploymentHistoryEntry(
                    m.Id, m.CompanyId, companyName, m.EmployeeId, emp.EmployeeNumber ?? string.Empty,
                    emp.EmployeeName ?? string.Empty, emp.DepartmentId == Guid.Empty ? null : emp.DepartmentId,
                    emp.DepartmentName, "Movement", movementTypes.GetValueOrDefault(m.MovementTypeId) ?? "Movement",
                    m.EffectiveDate, m.EndDate, $"{m.MovementNumber} · {movementTypes.GetValueOrDefault(m.MovementTypeId) ?? "Movement"}",
                    string.IsNullOrWhiteSpace(diffSummary) ? (m.Reason ?? "Completed") : diffSummary,
                    m.ExecutedAtUtc ?? m.UpdatedAtUtc ?? m.CreatedAtUtc));
            }
        }

        return entries
            .OrderByDescending(e => e.EffectiveDate)
            .ThenByDescending(e => e.RecordedAtUtc)
            .ToArray();
    }

    private static PersonnelOverviewActivityItem ToActivity(EmploymentContract c, Dictionary<Guid, string> companyNames,
        Dictionary<(Guid CompanyId, Guid EmployeeId), (Guid DepartmentId, string DepartmentName, string EmployeeNumber, string EmployeeName)> empMap)
    {
        var emp = empMap.GetValueOrDefault((c.CompanyId, c.EmployeeId));
        return new(c.Id, c.CompanyId, companyNames.GetValueOrDefault(c.CompanyId) ?? string.Empty,
            "Contract", c.ContractNumber, emp.EmployeeName ?? string.Empty, c.Status.ToString(),
            c.StartDate, c.UpdatedAtUtc ?? c.CreatedAtUtc);
    }

    private static PersonnelOverviewActivityItem ToActivity(EmployeeMovement m, Dictionary<Guid, string> companyNames,
        Dictionary<(Guid CompanyId, Guid EmployeeId), (Guid DepartmentId, string DepartmentName, string EmployeeNumber, string EmployeeName)> empMap)
    {
        var emp = empMap.GetValueOrDefault((m.CompanyId, m.EmployeeId));
        return new(m.Id, m.CompanyId, companyNames.GetValueOrDefault(m.CompanyId) ?? string.Empty,
            "Movement", m.MovementNumber, emp.EmployeeName ?? string.Empty, m.Status.ToString(),
            m.EffectiveDate, m.ExecutedAtUtc ?? m.UpdatedAtUtc ?? m.CreatedAtUtc);
    }
}
