using Identity.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

public sealed class EmployeeDirectory(OrganizationDbContext db) : IEmployeeDirectory
{
    public Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id == employeeId && !e.IsArchived && status.AllowsAccess &&
                    e.CurrentEmploymentStartDate <= today && (e.SeparationDate == null || e.SeparationDate > today)
                select new EmployeeAccess(e.DepartmentId, e.AccessStamp)).SingleOrDefaultAsync(ct);
    }
}
