using Organization.Application.Interfaces;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class CandidateEmploymentDirectory(IApprovalOrganizationDirectory organization, IVacancyDirectory dates) : ICandidateEmploymentDirectory
{
    public async Task<CandidateEmploymentOption[]> EmployeesAsync(Guid company, Guid[]? ids, CancellationToken ct)
    {
        var today = await dates.BusinessDateAsync(company, ct);
        return (await organization.EmploymentsAsync(company, today, ids, ct))
            .Select(x => new CandidateEmploymentOption(x.EmployeeId, x.Name, x.EmployeeNumber, x.IsEligible)).ToArray();
    }
}
