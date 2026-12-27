using Identity.Application.Interfaces;
using Leave.Application;
using Microsoft.AspNetCore.Http;

namespace HrisSys.Api.Integrations;

internal sealed class LeaveRecoveryCompany(CurrentAccess access, IHttpContextAccessor http) : ILeaveRecoveryCompany
{
    public void Select(Guid companyId)
    {
        if (http.HttpContext is not null || access.CompanyId is not null || companyId == Guid.Empty)
            throw new InvalidOperationException("Leave recovery requires a fresh background scope and a company.");
        // The worker receives the company from a persisted intent. This scope grants Organization reads only.
        access.CompanyId = companyId;
        access.SelectedCompanyIds = [companyId];
        access.GroupRead = true;
    }
}
