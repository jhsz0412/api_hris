using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Persistence.Repositories;

internal sealed class CareersOrganizationDirectory(OrganizationDbContext db) : ICareersOrganizationDirectory
{
    public Task<CareersCompany?> ActiveCompanyAsync(string normalizedCode, CancellationToken ct) =>
        db.Companies.IgnoreQueryFilters().AsNoTracking().Where(x => x.IsActive && x.Code == normalizedCode)
            .Select(x => new CareersCompany(x.Id, x.Code, x.DisplayName, x.TimeZone)).SingleOrDefaultAsync(ct);

    public Task<CareersCompany?> ActiveCompanyAsync(Guid id, CancellationToken ct) =>
        db.Companies.IgnoreQueryFilters().AsNoTracking().Where(x => x.IsActive && x.Id == id)
            .Select(x => new CareersCompany(x.Id, x.Code, x.DisplayName, x.TimeZone)).SingleOrDefaultAsync(ct);

    public async Task<CareersLabels> LabelsAsync(Guid companyId, Guid departmentId, Guid employmentTypeId, Guid? locationId, CancellationToken ct)
    {
        var department = await db.Departments.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == companyId && x.Id == departmentId && x.IsActive)
            .Select(x => x.Name).SingleOrDefaultAsync(ct);
        var type = await db.EmploymentTypes.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == companyId && x.Id == employmentTypeId && x.IsActive)
            .Select(x => x.Name).SingleOrDefaultAsync(ct);
        var location = locationId is Guid id ? await db.WorkLocations.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == companyId && x.Id == id)
            .Select(x => x.Name).SingleOrDefaultAsync(ct) : null;
        return new(department, type, location);
    }
}
