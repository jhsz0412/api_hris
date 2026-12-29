using Identity.Application.Interfaces;
using Onboarding.Application;
using Onboarding.Domain;
using Organization.Application.Interfaces;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class OnboardingReadiness(ICompanyContext company, IOrganizationRepository organization,
    IEmploymentContractRepository contracts, IIdentityRepository identity) : IOnboardingReadiness
{
    private EmploymentContract[]? companyContracts;

    public async Task<SourceReadiness> CheckAsync(OnboardingRecord record, CancellationToken ct)
    {
        if (company.CompanyId != record.CompanyId || company.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
        var methods = record.Tasks.Where(x => x.Status != OnboardingTaskStatus.Waived).Select(x => x.Verification).ToHashSet();
        var contract = methods.Contains(TaskVerification.Contract) &&
            (companyContracts ??= await contracts.ListAsync(record.CompanyId, ct)).Any(x => x.EmployeeId == record.EmployeeId && x.IsPrimary &&
                x.SignedDate.HasValue && x.Status is EmploymentContractStatus.Signed or EmploymentContractStatus.Active &&
                x.StartDate <= record.StartDate && (!x.EndDate.HasValue || x.EndDate >= record.StartDate));
        var account = methods.Contains(TaskVerification.Account) &&
            await identity.HasActiveEmployeeAccountAsync(record.CompanyId, record.EmployeeId, ct);
        var documentTypes = new HashSet<Guid>();
        if (methods.Contains(TaskVerification.DocumentRequirement))
        {
            var result = await organization.EmployeeCompletenessReadAsync(record.EmployeeId, EmployeeReadScope.Global,
                EmployeeReadScope.None, EmployeeReadScope.Global, EmployeeReadScope.None, ct);
            if (result is not null)
                documentTypes = (result.DocumentRequirements ?? [])
                    .Where(x => x.Status is "Compliant" or "Expiring" or "Exempt").Select(x => x.DocumentTypeId).ToHashSet();
        }
        return new(contract, account, documentTypes);
    }
}
