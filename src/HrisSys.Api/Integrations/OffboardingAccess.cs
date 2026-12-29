using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Offboarding.Application;
using Offboarding.Infrastructure.Persistence;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class OffboardingAccess(CurrentAccess current, CompanyAccess scope) : IOffboardingAccess
{
    public OffboardingActor Require(string permission, bool write)
    {
        if (!Has(permission, write) || scope.CompanyId is not Guid companyId)
            throw new UnauthorizedAccessException();
        return new(companyId, current.Id, current.EmployeeByCompany.TryGetValue(companyId, out var employeeId) ? employeeId : null);
    }

    public bool Has(string permission, bool write) =>
        current.SessionId is not null && !current.MustChangePassword && scope.CompanyId is Guid companyId &&
        scope.ReadCompanyIds.Count == 1 && (write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)) &&
        current.Grants.Any(x => x.CompanyId == companyId &&
            (x.Permission == permission || permission == OffboardingPermissions.Act && x.Permission == OffboardingPermissions.Manage) &&
            (x.ScopeType == ScopeType.Organization || permission == OffboardingPermissions.Own && x.ScopeType == ScopeType.Own));
}

internal sealed class OffboardingDirectory(ICompanyContext context, IOrganizationRepository organization,
    IEmployeeDocumentRepository documents) : IOffboardingDirectory
{
    public async Task<Choice[]> DepartmentsAsync(Guid companyId, CancellationToken ct)
    {
        if (context.CompanyId != companyId || context.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
        return (await organization.DepartmentsAsync(ct)).Where(x => x.IsActive)
            .Select(x => new Choice(x.Id, x.Name)).ToArray();
    }

    public async Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct)
    {
        var departments = await DepartmentsAsync(companyId, ct);
        var positions = (await organization.PositionsListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new Choice(x.Id, x.Title)).ToArray();
        var assignments = (await organization.DepartmentPositionsAsync(null, null, ct)).Where(x => x.IsActive)
            .Select(x => new PositionChoice(x.PositionId, x.DepartmentId)).ToArray();
        var employees = (await organization.EmployeesReadAsync(false, false, EmployeeReadScope.Global, EmployeeReadScope.None, ct))
            .Where(x => x.CompanyId == companyId && !x.IsArchived)
            .Select(x => new Choice(x.Id, $"{x.EmployeeNumber} · {x.FirstName} {x.LastName}")).ToArray();
        var documentTypes = (await documents.DocumentTypesAsync(ct)).Where(x => x.CompanyId == companyId && x.IsActive && x.IsRequired)
            .Select(x => new Choice(x.Id, x.Name)).ToArray();
        var reasons = (await organization.SeparationReasonsAsync(ct)).Select(x => new Choice(x.Id, x.Name)).ToArray();
        return new(departments, positions, assignments, employees, documentTypes, reasons);
    }
}

internal sealed class OffboardingDesignTimeFactory : IDesignTimeDbContextFactory<OffboardingDbContext>
{
    public OffboardingDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<OffboardingDbContext>()
        .UseSqlServer(sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "offboarding")).Options);
}
