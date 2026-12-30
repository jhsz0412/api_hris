using Benefits.Application;
using Benefits.Infrastructure;
using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HrisSys.Api.Integrations;

internal sealed class BenefitsAccess(CurrentAccess current, CompanyAccess scope) : IBenefitsAccess
{
    public BenefitsActor Require(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword || scope.CompanyId is not Guid company ||
            scope.ReadCompanyIds.Count != 1 || !(write ? scope.CanWriteCompany(company) : scope.CanReadCompany(company)))
            throw new UnauthorizedAccessException();
        var employee = current.EmployeeByCompany.TryGetValue(company, out var id) ? (Guid?)id : null;
        var grants = current.Grants.Where(x => x.CompanyId == company && x.Permission == permission).ToArray();
        if (!grants.Any(x => x.ScopeType == ScopeType.Organization))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, employee, true);
    }
}

internal sealed class BenefitsDesignTimeFactory : IDesignTimeDbContextFactory<BenefitsDbContext>
{
    public BenefitsDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<BenefitsDbContext>();
        BenefitsDbContext.Configure(builder);
        return new(builder.Options);
    }
}
