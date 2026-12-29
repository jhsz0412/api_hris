using EmployeeRelations.Application;
using Offboarding.Application;
using Offboarding.Domain;
using Onboarding.Application;
using Performance.Application;

namespace HrisSys.Api.Integrations;

internal sealed class PerformanceRelatedSources(IOnboardingAccess onboardingAccess, IOnboardingRepository onboarding,
    IOffboardingAccess offboardingAccess, IOffboardingRepository offboarding, IEmployeeRelationsAccess relationsAccess,
    IDisciplinaryCaseRepository relations) : IPerformanceRelatedSources
{
    public async Task<Dictionary<Guid, string>> OnboardingAsync(Guid company, CancellationToken ct)
    {
        if (!onboardingAccess.Has(OnboardingPermissions.Read, false) ||
            onboardingAccess.Require(OnboardingPermissions.Read, false).CompanyId != company) return [];
        return (await onboarding.ListAsync(company, ct)).GroupBy(x => x.EmployeeId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(item => item.StartDate).First().Status.ToString());
    }

    public async Task<PerformanceChoice[]> CasesAsync(Guid company, Guid employee, CancellationToken ct)
    {
        try
        {
            if (relationsAccess.RequireCompany(EmployeeRelationsCasePermissions.CasesConfidentialRead, false).CompanyId != company)
                return [];
            return (await relations.ListAsync(company, null, ct)).Where(x => x.RespondentEmployeeId == employee)
                .Select(x => new PerformanceChoice(x.Id, x.CaseNumber)).ToArray();
        }
        catch (UnauthorizedAccessException) { return []; }
    }

    public async Task<PerformanceSeparationReference?> SeparationAsync(Guid company, Guid employee, CancellationToken ct)
    {
        if (!offboardingAccess.Has(OffboardingPermissions.Read, false) ||
            offboardingAccess.Require(OffboardingPermissions.Read, false).CompanyId != company) return null;
        var separation = (await offboarding.ListAsync(company, employee, false, ct))
            .Where(x => x.Status != OffboardingCaseState.Cancelled).OrderByDescending(x => x.EffectiveDate).FirstOrDefault();
        return separation is null ? null : new(separation.Id, separation.Status.ToString(), separation.EffectiveDate);
    }
}
