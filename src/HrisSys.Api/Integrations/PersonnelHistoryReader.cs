using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

internal sealed class PersonnelHistoryReader(OrganizationDbContext org) : IPersonnelHistoryReader
{
    public Task<Dictionary<Guid, string>> CompanyNamesAsync(Guid[] companyIds, CancellationToken ct) =>
        companyIds.Length == 0
            ? Task.FromResult(new Dictionary<Guid, string>())
            : org.Companies.IgnoreQueryFilters().AsNoTracking()
                .Where(c => companyIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.DisplayName, ct);

    public async Task<Dictionary<(Guid CompanyId, Guid EmployeeId), (Guid DepartmentId, string DepartmentName, string EmployeeNumber, string EmployeeName)>> EmployeeContextAsync(
        Guid[] companyIds, CancellationToken ct)
    {
        if (companyIds.Length == 0)
            return [];

        var rows = await (
            from e in org.Employees.IgnoreQueryFilters().AsNoTracking()
            join d in org.Departments.IgnoreQueryFilters().AsNoTracking()
                on new { e.CompanyId, Id = e.DepartmentId } equals new { d.CompanyId, d.Id }
            where companyIds.Contains(e.CompanyId)
            select new
            {
                e.CompanyId,
                e.Id,
                e.DepartmentId,
                DepartmentName = d.Name,
                e.EmployeeNumber,
                EmployeeName = e.FirstName + " " + e.LastName
            }).ToArrayAsync(ct);

        return rows.ToDictionary(x => (x.CompanyId, x.Id), x => (x.DepartmentId, x.DepartmentName, x.EmployeeNumber, x.EmployeeName));
    }

    public async Task<OrganizationHistoryItem[]> ReadOrganizationHistoryAsync(Guid[] companyIds, Guid? employeeId,
        Guid? departmentId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (companyIds.Length == 0) return [];

        var companyMap = await CompanyNamesAsync(companyIds, ct);
        var deptMap = await org.Departments.IgnoreQueryFilters().AsNoTracking()
            .Where(d => companyIds.Contains(d.CompanyId))
            .ToDictionaryAsync(d => (d.CompanyId, d.Id), d => d.Name, ct);
        var posMap = await org.Positions.IgnoreQueryFilters().AsNoTracking()
            .Where(p => companyIds.Contains(p.CompanyId))
            .ToDictionaryAsync(p => (p.CompanyId, p.Id), p => p.Title, ct);
        var statusMap = await org.EmploymentStatuses.IgnoreQueryFilters().AsNoTracking()
            .Where(s => companyIds.Contains(s.CompanyId))
            .ToDictionaryAsync(s => (s.CompanyId, s.Id), s => s.Name, ct);
        var empMap = await org.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(e => companyIds.Contains(e.CompanyId) && (!employeeId.HasValue || e.Id == employeeId))
            .ToDictionaryAsync(e => e.Id, e => new { e.CompanyId, e.EmployeeNumber, Name = e.FirstName + " " + e.LastName, e.DepartmentId }, ct);

        var items = new List<OrganizationHistoryItem>();

        var assignments = await org.EmployeeAssignments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => companyIds.Contains(a.CompanyId) &&
                (!employeeId.HasValue || a.EmployeeId == employeeId) &&
                (!departmentId.HasValue || a.DepartmentId == departmentId) &&
                (!from.HasValue || a.EffectiveFrom >= from) &&
                (!to.HasValue || a.EffectiveFrom <= to))
            .ToArrayAsync(ct);

        foreach (var a in assignments)
        {
            if (!empMap.TryGetValue(a.EmployeeId, out var emp)) continue;
            var deptName = deptMap.GetValueOrDefault((a.CompanyId, a.DepartmentId)) ?? string.Empty;
            var posName = posMap.GetValueOrDefault((a.CompanyId, a.PositionId)) ?? string.Empty;
            items.Add(new OrganizationHistoryItem(
                a.Id, a.CompanyId, companyMap.GetValueOrDefault(a.CompanyId) ?? string.Empty,
                a.EmployeeId, emp.EmployeeNumber, emp.Name, a.DepartmentId, deptName,
                "Organization", a.IsPrimary ? "Assignment" : "Concurrent Assignment",
                a.EffectiveFrom, a.EffectiveTo, $"{deptName} · {posName}", a.Reason, a.CreatedAtUtc, a.PersonnelActionId));
        }

        var statuses = await org.EmployeeEmploymentHistories.IgnoreQueryFilters().AsNoTracking()
            .Where(h => companyIds.Contains(h.CompanyId) &&
                (!employeeId.HasValue || h.EmployeeId == employeeId) &&
                (!from.HasValue || h.EffectiveDate >= from) &&
                (!to.HasValue || h.EffectiveDate <= to))
            .ToArrayAsync(ct);

        foreach (var h in statuses)
        {
            if (!empMap.TryGetValue(h.EmployeeId, out var emp)) continue;
            if (departmentId.HasValue && emp.DepartmentId != departmentId) continue;
            var prevName = h.PreviousStatusId.HasValue ? statusMap.GetValueOrDefault((h.CompanyId, h.PreviousStatusId.Value)) : null;
            var nextName = statusMap.GetValueOrDefault((h.CompanyId, h.NewStatusId)) ?? string.Empty;
            var deptName = deptMap.GetValueOrDefault((h.CompanyId, emp.DepartmentId)) ?? string.Empty;
            items.Add(new OrganizationHistoryItem(
                h.Id, h.CompanyId, companyMap.GetValueOrDefault(h.CompanyId) ?? string.Empty,
                h.EmployeeId, emp.EmployeeNumber, emp.Name, emp.DepartmentId, deptName,
                "Organization", "Employment Status", h.EffectiveDate, null,
                prevName is null ? nextName : $"{prevName} → {nextName}", h.Reason, h.CreatedAtUtc, h.PersonnelActionId));
        }

        return items.ToArray();
    }
}
