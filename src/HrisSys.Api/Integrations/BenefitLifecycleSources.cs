using Benefits.Application;
using Offboarding.Application;
using Offboarding.Domain;
using Onboarding.Application;
using Performance.Application;
using PersonnelManagement.Application;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class BenefitLifecycleSources(IOnboardingAccess onboardingAccess, IOnboardingRepository onboarding,
    IOffboardingAccess offboardingAccess, IOffboardingRepository offboarding,
    IRecruitmentAccess recruitmentAccess, ICompletedHireReader hires, JobOfferService offers,
    IPersonnelAccess personnelAccess, IPersonnelHistoryReader history,
    IPerformanceAccess performanceAccess, IFinalEvaluations results) : IBenefitLifecycleSources
{
    public async Task<BenefitLifecycleReference[]> ReferencesAsync(Guid company, Guid employee, DateOnly today,
        bool includePerformance, CancellationToken ct)
    {
        var references = new List<BenefitLifecycleReference>();
        if (onboardingAccess.Has(OnboardingPermissions.Read, false) &&
            onboardingAccess.Require(OnboardingPermissions.Read, false).CompanyId == company)
        {
            var current = (await onboarding.ListAsync(company, ct)).Where(x => x.EmployeeId == employee)
                .OrderByDescending(x => x.StartDate).FirstOrDefault();
            if (current is not null) references.Add(new("Onboarding", current.Id, current.Status.ToString(), current.StartDate));
        }
        if (offboardingAccess.Has(OffboardingPermissions.Read, false) &&
            offboardingAccess.Require(OffboardingPermissions.Read, false).CompanyId == company)
        {
            var current = (await offboarding.ListAsync(company, employee, false, ct))
                .Where(x => x.Status != OffboardingCaseState.Cancelled).OrderByDescending(x => x.EffectiveDate).FirstOrDefault();
            if (current is not null) references.Add(new("Offboarding", current.Id, current.Status.ToString(), current.EffectiveDate));
        }
        if (recruitmentAccess.HasCompanyWidePermission(company, RecruitmentPermissions.OffersRead))
        {
            var hire = (await hires.ListAsync(company, ct)).FirstOrDefault(x => x.EmployeeId == employee);
            if (hire is not null)
            {
                var offer = (await offers.GetAsync(hire.OfferId, ct)).Offer;
                var label = string.IsNullOrWhiteSpace(offer.BenefitsSummary) ? offer.Number : offer.Number + " · " + offer.BenefitsSummary;
                references.Add(new("Recruitment", offer.Id, label, offer.ProposedStartDate));
            }
        }
        if (personnelAccess.AuthorizedCompanyIds(PersonnelManagementPermissions.HistoryRead, false).Contains(company))
        {
            var recent = await history.ReadOrganizationHistoryAsync([company], employee, null, today.AddDays(-90), today, ct);
            references.AddRange(recent.OrderByDescending(x => x.EffectiveDate).Take(5)
                .Select(x => new BenefitLifecycleReference("Employment history", x.Id, x.Title, x.EffectiveDate)));
        }
        if (includePerformance)
        {
            try
            {
                var actor = performanceAccess.Require(PerformancePermissions.HistoryRead, false);
                if (actor.CompanyId == company && actor.CompanyWide)
                    references.AddRange((await results.FinalizedChoicesAsync(company, employee, false, ct))
                        .Take(10).Select(x => new BenefitLifecycleReference("Performance", x.Id, x.Name)));
            }
            catch (UnauthorizedAccessException) { }
        }
        return references.ToArray();
    }
}
