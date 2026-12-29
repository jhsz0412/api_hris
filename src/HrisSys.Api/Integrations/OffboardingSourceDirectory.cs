using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Offboarding.Application;
using Offboarding.Domain;
using Onboarding.Application;
using Organization.Application.Interfaces;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OffboardingSourceDirectory(ICompanyContext context, ISeparationDirectory directory,
    EmploymentContractService contracts, DisciplinaryActionService actions, IDisciplinaryActionRepository actionTypes,
    IOnboardingRepository onboarding) : IOffboardingSourceDirectory
{
    public async Task<OffboardingSource[]> DiscoverAsync(Guid company, CancellationToken ct)
    {
        var today = await directory.TodayAsync(company, ct);
        var results = new List<OffboardingSource>();
        try
        {
            var items = await contracts.ListAsync(ct);
            results.AddRange(items.Where(x => x.Status is "Expired" or "Terminated" or "Completed" ||
                    x.Status == "Active" && x.EndDate.HasValue && x.EndDate.Value.DayNumber - today.DayNumber <= 90)
                .Select(x => new OffboardingSource(SeparationSource.Contract, x.Id, x.EmployeeId, x.ContractNumber,
                    x.TerminationDate ?? x.EndDate)));
        }
        catch (UnauthorizedAccessException) { }

        try
        {
            var items = await actions.ListAsync(null, ct);
            foreach (var item in items.Where(x => x.Status is DisciplinaryActionStatus.PendingExecution or
                DisciplinaryActionStatus.Scheduled or DisciplinaryActionStatus.Executed))
            {
                if (await actionTypes.ActionTypeCodeAsync(company, item.ActionTypeId, ct) == "DISMISSAL-RECOMMENDATION")
                    results.Add(new(SeparationSource.DisciplinaryAction, item.Id, item.EmployeeId, item.ActionNumber, item.EffectiveDate));
            }
        }
        catch (UnauthorizedAccessException) { }
        return results.ToArray();
    }

    public async Task<bool> HasOpenOnboardingAsync(Guid company, Guid employee, CancellationToken ct)
    {
        if (context.CompanyId != company || context.ReadCompanyIds.Count != 1) throw new UnauthorizedAccessException();
        return (await onboarding.ForEmploymentAsync(company, employee, ct)).Any(x => x.Active);
    }
}
