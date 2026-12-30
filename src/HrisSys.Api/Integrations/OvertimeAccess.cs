using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Leave.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Organization.Application.Interfaces;
using Overtime.Application;
using Overtime.Infrastructure;

namespace HrisSys.Api.Integrations;

internal sealed class OvertimeAccess(CurrentAccess current, CompanyAccess companies) : IOvertimeAccess
{
    public OvertimeActor Require(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword || companies.CompanyId is not Guid company ||
            companies.ReadCompanyIds.Count != 1 || !(write ? companies.CanWriteCompany(company) : companies.CanReadCompany(company)) ||
            !current.Grants.Any(x => x.CompanyId == company && x.Permission == permission && (permission switch
            {
                OvertimePermissions.PoliciesRead or OvertimePermissions.PoliciesManage => x.ScopeType == ScopeType.Organization,
                OvertimePermissions.SelfOwn => x.ScopeType is ScopeType.Organization or ScopeType.Own,
                _ => true
            })))
            throw new UnauthorizedAccessException();
        var employee = current.EmployeeByCompany.TryGetValue(company, out var id) ? (Guid?)id : null;
        if (permission == OvertimePermissions.SelfOwn && employee is null) throw new UnauthorizedAccessException();
        return new(company, current.Id, employee);
    }
}

internal sealed class OvertimePolicyDirectory(IOrganizationRepository organization, ILeavePolicyRepository leave) : IOvertimePolicyDirectory
{
    public async Task<OvertimePolicyOptions> OptionsAsync(Guid company, CancellationToken ct)
    {
        var types = (await organization.EmploymentTypesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new OvertimePolicyChoice(x.Id, x.Name)).ToArray();
        var statuses = (await organization.EmploymentStatusesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new OvertimePolicyChoice(x.Id, x.Name)).ToArray();
        var leaveTypes = (await leave.ListTypesAsync(company, ct)).Where(x => x.IsActive && x.RequiresBalance)
            .Select(x => new OvertimePolicyChoice(x.Id, x.Name)).ToArray();
        return new(types, statuses, leaveTypes);
    }
}

internal sealed class OvertimeDesignTimeFactory : IDesignTimeDbContextFactory<OvertimeDbContext>
{
    public OvertimeDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<OvertimeDbContext>();
        OvertimeDbContext.Configure(builder);
        return new(builder.Options);
    }
}
