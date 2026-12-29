using Onboarding.Application;
using Organization.Application.Interfaces;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OnboardingSources(ICompanyContext context, IOrganizationRepository organization,
    ICompletedHireReader hires, IApprovalOrganizationDirectory dates, TimeProvider clock) : IOnboardingSources
{
    public async Task<OnboardingEmployment[]> EmployeesAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var today = await TodayAsync(companyId, ct);
        var eligibleStatuses = (await organization.EmploymentStatusesListAsync(ct)).Where(x => x.AllowsAccess)
            .Select(x => x.Id).ToHashSet();
        return (await organization.EmployeesReadAsync(true, false, EmployeeReadScope.Global, EmployeeReadScope.None, ct))
            .Where(x => x.CompanyId == companyId).Select(x => new OnboardingEmployment(x.Id,
                $"{x.EmployeeNumber} · {x.FirstName} {x.LastName}", x.DepartmentId, x.PositionId,
                x.ReportsToEmployeeId, x.CurrentEmploymentStartDate,
                !x.IsArchived && eligibleStatuses.Contains(x.EmploymentStatusId) &&
                (!x.SeparationDate.HasValue || x.SeparationDate > today))).ToArray();
    }

    public async Task<HiringSource[]> HiresAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return (await hires.ListAsync(companyId, ct)).Select(x => new HiringSource(x.OfferId, x.EmployeeId, x.OfferNumber)).ToArray();
    }

    public async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await dates.TimeZoneAsync(companyId, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    private void EnsureCompany(Guid companyId)
    {
        if (context.CompanyId != companyId || context.ReadCompanyIds.Count != 1) throw new UnauthorizedAccessException();
    }
}
