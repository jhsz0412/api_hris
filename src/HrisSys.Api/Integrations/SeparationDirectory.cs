using EmployeeRelations.Application;
using Identity.Application.Interfaces;
using Offboarding.Application;
using Offboarding.Domain;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

internal sealed partial class SeparationDirectory(ICompanyContext context, IOrganizationRepository organization,
    IApprovalOrganizationDirectory dates, EmploymentContractService contracts, DisciplinaryActionService actions,
    EmployeeDocumentService documents, IConfiguration configuration, TimeProvider clock) : ISeparationDirectory
{
    private static readonly Guid Resignation = new("566f4400-022d-407a-b907-000000000050");

    public bool IsVoluntary(Guid reasonId) => reasonId == Resignation;

    public async Task<DateOnly> TodayAsync(Guid company, CancellationToken ct)
    {
        EnsureCompany(company);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await dates.TimeZoneAsync(company, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    public async Task<OffboardingEmployment[]> EmployeesAsync(Guid company, CancellationToken ct)
    {
        var today = await TodayAsync(company, ct);
        return (await organization.EmployeesReadAsync(true, false, EmployeeReadScope.Global, EmployeeReadScope.None, ct))
            .Where(x => x.CompanyId == company).Select(x => new OffboardingEmployment(x.Id,
                $"{x.EmployeeNumber} · {x.FirstName} {x.LastName}", x.DepartmentId, x.PositionId,
                x.ReportsToEmployeeId, x.CurrentEmploymentStartDate,
                !x.IsArchived && x.CurrentEmploymentStartDate <= today &&
                (!x.SeparationDate.HasValue || x.SeparationDate >= today))).ToArray();
    }

    public async Task<Choice[]> ReasonsAsync(Guid company, CancellationToken ct)
    {
        EnsureCompany(company);
        return (await organization.SeparationReasonsAsync(ct)).Select(x => new Choice(x.Id, x.Name)).ToArray();
    }

    public int NoticeDays(Guid company, Guid reason)
    {
        EnsureCompany(company);
        return Math.Clamp(configuration.GetValue<int>($"Offboarding:Companies:{company:D}:NoticeDays:{reason:D}"), 0, 365);
    }

    public async Task<SourceOptions> SourcesAsync(Guid company, Guid employee, bool self, CancellationToken ct)
    {
        EnsureCompany(company);
        if (!(await EmployeesAsync(company, ct)).Any(x => x.Id == employee)) throw new KeyNotFoundException();
        DocumentOption[] available;
        try
        {
            var files = self ? await documents.ListSelfAsync(ct) : await documents.ListAsync(employee, ct);
            available = files.Where(x => x.EmployeeId == employee && x.CurrentVersionId != Guid.Empty)
                .Select(x => new DocumentOption(x.Id, x.CurrentVersionId, x.DocumentTypeName + " · " + x.OriginalFileName)).ToArray();
        }
        catch (UnauthorizedAccessException) { available = []; }
        if (self) return new([], [], available);
        SeparationSourceOption[] contractOptions;
        try
        {
            contractOptions = (await contracts.ListAsync(ct, new(EmployeeId: employee)))
                .Select(x => new SeparationSourceOption(x.Id, x.ContractNumber)).ToArray();
        }
        catch (UnauthorizedAccessException) { contractOptions = []; }

        SeparationSourceOption[] actionOptions;
        try
        {
            actionOptions = (await actions.ListAsync(employee, ct)).Select(x => new SeparationSourceOption(x.Id, x.ActionNumber)).ToArray();
        }
        catch (UnauthorizedAccessException) { actionOptions = []; }
        return new(contractOptions, actionOptions, available);
    }

    public async Task ValidateReferencesAsync(Guid company, Guid employee, SeparationReferences references, bool self, CancellationToken ct)
    {
        EnsureCompany(company);
        if (references.ContractId is Guid contract && (await contracts.GetAsync(contract, ct)).EmployeeId != employee)
            throw new ArgumentException("The contract belongs to a different employment.");
        if (references.DisciplinaryActionId is Guid action && !(await actions.ListAsync(employee, ct)).Any(x => x.Id == action))
            throw new ArgumentException("The disciplinary action is unavailable for this employment.");
        if (references.DocumentId is Guid document)
        {
            var linked = self ? await documents.GetSelfAsync(document, ct) : await documents.GetAsync(employee, document, ct);
            if (linked.EmployeeId != employee || !linked.Versions.Any(x => x.Id == references.DocumentVersionId))
                throw new ArgumentException("Select an authorized Employee Files version.");
        }
    }

    private void EnsureCompany(Guid company)
    {
        if (company == Guid.Empty || context.CompanyId != company || context.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
    }
}

internal sealed class EmploymentApprovalRecoveryCompany(CurrentAccess current, IHttpContextAccessor http)
    : IOffboardingRecoveryCompany, Performance.Application.IPerformanceRecoveryCompany, Benefits.Application.IBenefitRecoveryCompany,
        Overtime.Application.IOvertimeRecoveryCompany
{
    public IDisposable Enter(Guid company)
    {
        if (company == Guid.Empty || http.HttpContext is not null || current.CompanyId is not null)
            throw new InvalidOperationException("Approval recovery requires a background company scope.");
        current.CompanyId = company;
        current.SelectedCompanyIds = [company];
        current.GroupRead = true;
        return new Reset(current);
    }

    private sealed class Reset(CurrentAccess current) : IDisposable
    {
        public void Dispose()
        {
            current.CompanyId = null;
            current.SelectedCompanyIds = [];
            current.GroupRead = false;
        }
    }
}
