using Identity.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

public sealed class EmployeeDirectory(OrganizationDbContext db, Identity.Infrastructure.Persistence.IdentityDbContext identity) : IEmployeeDirectory
{
    public Task<bool> DepartmentExistsAsync(Guid id, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.Id == id, ct);

    public Task<Guid[]> MatchingEmployeesAsync(Guid[] own, Guid[] managers, Guid[] departments, CancellationToken ct) =>
        db.Employees.AsNoTracking().Where(e => !e.IsArchived && (
                own.Contains(e.Id) ||
                managers.Contains(e.Id) || (e.ReportsToEmployeeId != null && managers.Contains(e.ReportsToEmployeeId.Value)) ||
                (departments.Length > 0 && departments.Contains(e.DepartmentId))))
            .Select(e => e.Id).ToArrayAsync(ct);

    public Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id == employeeId && !e.IsArchived && status.AllowsAccess && e.CurrentEmploymentStartDate <= today &&
                    (e.SeparationDate == null || e.SeparationDate > today)
                select new EmployeeAccess(e.DepartmentId, e.AccessStamp)).SingleOrDefaultAsync(ct);
    }

    public Task<EmployeeAccess?> ResolveAuthenticationAsync(Guid employeeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // Authentication validates the linked employment before a company has been selected.
        // Business matching above remains subject to the selected-company query filters.
        return (from e in db.Employees.IgnoreQueryFilters().AsNoTracking()
                join status in db.EmploymentStatuses.IgnoreQueryFilters() on e.EmploymentStatusId equals status.Id
                where e.Id == employeeId && !e.IsArchived && status.AllowsAccess &&
                    e.CurrentEmploymentStartDate <= today && (e.SeparationDate == null || e.SeparationDate > today)
                select new EmployeeAccess(e.DepartmentId, e.AccessStamp)).SingleOrDefaultAsync(ct);
    }

    public async Task<EmployeeAccess?> ResolveUserAuthenticationAsync(Guid userId, Guid employeeId, CancellationToken ct)
    {
        var legacy = await ResolveAuthenticationAsync(employeeId, ct);
        if (legacy is not null) return legacy;
        var employments = await identity.CompanyMemberships.AsNoTracking().Where(m => m.PrincipalId == userId &&
            !m.IsService && m.IsActive && m.EmployeeId != null).Select(m => new { m.CompanyId, m.EmployeeId }).ToArrayAsync(ct);
        foreach (var employment in employments.OrderBy(m => m.EmployeeId))
        {
            if (!await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.Id == employment.EmployeeId && e.CompanyId == employment.CompanyId, ct) ||
                !await db.Companies.IgnoreQueryFilters().AnyAsync(c => c.Id == employment.CompanyId && c.IsActive, ct)) continue;
            if (await ResolveAuthenticationAsync(employment.EmployeeId!.Value, ct) is { } active) return active;
        }
        return null;
    }
}
