using Offboarding.Domain;

namespace Offboarding.Application;

public sealed record OffboardingSource(SeparationSource Kind, Guid Id, Guid EmployeeId, string Name, DateOnly? Date, Guid? ReasonId = null, DateOnly? LastWorkingDay = null);
public interface IOffboardingSourceDirectory
{
    Task<OffboardingSource[]> DiscoverAsync(Guid company, CancellationToken ct);
    Task<bool> HasOpenOnboardingAsync(Guid company, Guid employee, CancellationToken ct);
}

public interface IOffboardingRepository
{
    Task<OffboardingCase[]> ListAsync(Guid company, Guid? employee, bool tasks, CancellationToken ct);
    Task<OffboardingCase?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct);
    void Add(OffboardingCase item);
    Task SaveAsync(CancellationToken ct);
}

public sealed record StartOffboarding(Guid EmployeeId, SeparationSource Source, Guid? SourceId,
    Guid ReasonId, DateOnly LastWorkingDay, DateOnly EffectiveDate, DateOnly TargetDate, Guid CoordinatorId,
    Guid? TemplateId, string? Authorization);
public sealed record OffboardingOptions(OffboardingEmployment[] Employees, Choice[] Reasons, OffboardingSource[] Sources, DateOnly Today);
public sealed record ApplicableClearance(Guid Id, string Name, bool Suggested);
public sealed record ClearanceView(Guid Id, string Name, string? Instructions, string Responsibility, Guid AssigneeId,
    string? AssigneeName, DateOnly DueDate, bool Mandatory, string Verification);
public sealed record OffboardingView(Guid Id, Guid EmployeeId, string? EmployeeName, Guid ReasonId, Guid? DepartmentId, string? Coordinator,
    DateOnly LastWorkingDay, DateOnly EffectiveDate, DateOnly TargetDate, string Source, Guid? SourceId,
    string Status, string TemplateName, int TemplateRevision, bool OpenOnboarding, byte[] RowVersion, ClearanceView[] Tasks);

public sealed partial class OffboardingCaseService(IOffboardingRepository cases, ISeparationRepository requests,
    ITemplateRepository templates, IOffboardingAccess access, ISeparationDirectory directory,
    IOffboardingSourceDirectory sources, TimeProvider clock)
{
    public async Task<OffboardingView[]> ListAsync(Guid? employee, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        return (await cases.ListAsync(company, employee, false, ct)).Select(x => View(x, roster, false, false)).ToArray();
    }

    public async Task<OffboardingView> DetailAsync(Guid id, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var item = await cases.FindAsync(company, id, false, ct) ?? throw new KeyNotFoundException();
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingOptions> OptionsAsync(CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Manage, false).CompanyId;
        var all = await cases.ListAsync(company, null, false, ct);
        var linked = all.Where(x => x.SourceId.HasValue).Select(x => (x.Source, x.SourceId!.Value)).ToHashSet();
        var employees = await directory.EmployeesAsync(company, ct);
        var openEmployees = all.Where(x => x.Status == OffboardingCaseState.Open).Select(x => x.EmployeeId).ToHashSet();
        var authorized = (await requests.ListAsync(company, null, ct)).Where(x => x.DulyAuthorized)
            .Select(x => new OffboardingSource(SeparationSource.Request, x.Id, x.EmployeeId,
                $"Separation request · {x.Requested:yyyy-MM-dd}", x.EffectiveDate, x.ReasonId, x.LastWorkingDay));
        var available = authorized.Concat(await sources.DiscoverAsync(company, ct))
            .Where(x => !linked.Contains((x.Kind, x.Id)) && !openEmployees.Contains(x.EmployeeId) &&
                employees.Any(employee => employee.Id == x.EmployeeId && employee.Eligible)).ToArray();
        return new(employees.Where(x => x.Eligible).ToArray(), await directory.ReasonsAsync(company, ct),
            available, await directory.TodayAsync(company, ct));
    }

    public async Task<ApplicableClearance[]> ApplicableAsync(Guid employeeId, Guid reason, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Manage, false).CompanyId;
        var employee = (await directory.EmployeesAsync(company, ct)).SingleOrDefault(x => x.Id == employeeId && x.Eligible)
            ?? throw new KeyNotFoundException();
        var matches = Applicable(await templates.ListAsync(company, ct), employee, reason);
        return matches.Select((x, i) => new ApplicableClearance(x.Id, x.Name, i == 0 && UniqueTop(matches))).ToArray();
    }

    public async Task<OffboardingView> InitializeAsync(StartOffboarding input, CancellationToken ct)
    {
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var company = actor.CompanyId;
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        if (roster.GetValueOrDefault(input.EmployeeId) is not { Eligible: true } employee ||
            roster.GetValueOrDefault(input.CoordinatorId) is not { Eligible: true })
            throw new ArgumentException("Choose an eligible company employment and coordinator.");
        var all = await cases.ListAsync(company, employee.Id, false, ct);
        if (all.Any(x => x.Status == OffboardingCaseState.Open || input.SourceId.HasValue && x.Source == input.Source && x.SourceId == input.SourceId))
            throw new InvalidOperationException("Offboarding already exists for this employment or source.");

        var (reason, last, effective, basis) = await ResolveSourceAsync(input, company, ct);
        if (last < employee.StartDate || !(await directory.ReasonsAsync(company, ct)).Any(x => x.Id == reason))
            throw new ArgumentException("Select a recognized separation type and valid employment dates.");
        var matches = Applicable(await templates.ListAsync(company, ct), employee, reason);
        var template = input.TemplateId.HasValue ? matches.SingleOrDefault(x => x.Id == input.TemplateId)
            : UniqueTop(matches) ? matches[0] : null;
        if (template is null) throw new ArgumentException("Choose an applicable template. Equally specific templates require explicit selection.");
        var record = new OffboardingCase(company, employee.Id, reason, last, effective, input.TargetDate, input.CoordinatorId,
            employee.SupervisorId, input.Source, input.SourceId, actor.UserId, basis, clock.GetUtcNow().UtcDateTime, template);
        if (record.Tasks.Any(task => roster.GetValueOrDefault(task.AssigneeId) is not { Eligible: true }))
            throw new ArgumentException("The template references an unavailable company employment.");
        cases.Add(record);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(record, ct);
    }

    private async Task<(Guid Reason, DateOnly Last, DateOnly Effective, string Basis)> ResolveSourceAsync(StartOffboarding input,
        Guid company, CancellationToken ct)
    {
        if (input.Source == SeparationSource.Request && input.SourceId is Guid requestId)
        {
            var request = await requests.FindAsync(company, requestId, false, ct);
            if (request is null || !request.DulyAuthorized || request.EmployeeId != input.EmployeeId)
                throw new ArgumentException("Select a duly authorized request for this employment.");
            return (request.ReasonId, request.LastWorkingDay, request.EffectiveDate, "Authority recorded on the separation request.");
        }
        if ((await requests.ListAsync(company, input.EmployeeId, ct)).Any(x => x.Current))
            throw new InvalidOperationException("Use or resolve the existing separation request before manual initialization.");
        if (input.Source != SeparationSource.Manual &&
            !(await sources.DiscoverAsync(company, ct)).Any(x => x.EmployeeId == input.EmployeeId && x.Id == input.SourceId && x.Kind == input.Source))
            throw new ArgumentException("Select an authorized source for this employment.");
        return (input.ReasonId, input.LastWorkingDay, input.EffectiveDate,
            input.Authorization ?? throw new ArgumentException("Document the independent separation authority."));
    }

    private static OffboardingTemplate[] Applicable(IEnumerable<OffboardingTemplate> items, OffboardingEmployment e, Guid reason) =>
        items.Where(x => x.IsActive && (!x.SeparationReasonId.HasValue || x.SeparationReasonId == reason) &&
            (!x.DepartmentId.HasValue || x.DepartmentId == e.DepartmentId) && (!x.PositionId.HasValue || x.PositionId == e.PositionId))
            .OrderByDescending(Priority).ThenBy(x => x.Name).ToArray();

    private static int Priority(OffboardingTemplate template) =>
        (template.DepartmentId.HasValue ? 2 : 0) + (template.PositionId.HasValue ? 2 : 0) +
        (template.SeparationReasonId.HasValue ? 2 : 0) + (template.IsDefault ? 1 : 0);

    private static bool UniqueTop(OffboardingTemplate[] matches) =>
        matches.Length > 0 && (matches.Length == 1 || Priority(matches[0]) > Priority(matches[1]));

    private async Task<OffboardingView> DetailViewAsync(OffboardingCase item, CancellationToken ct)
    {
        var roster = (await directory.EmployeesAsync(item.CompanyId, ct)).ToDictionary(x => x.Id);
        return View(item, roster, true, await sources.HasOpenOnboardingAsync(item.CompanyId, item.EmployeeId, ct));
    }

    private static OffboardingView View(OffboardingCase item, IReadOnlyDictionary<Guid, OffboardingEmployment> roster,
        bool detail, bool openOnboarding) =>
        new(item.Id, item.EmployeeId, roster.GetValueOrDefault(item.EmployeeId)?.Name, item.ReasonId,
            roster.GetValueOrDefault(item.EmployeeId)?.DepartmentId, roster.GetValueOrDefault(item.CoordinatorId)?.Name,
            item.LastWorkingDay, item.EffectiveDate, item.TargetDate, item.Source.ToString(), detail ? item.SourceId : null, item.Status.ToString(),
            item.TemplateName, item.TemplateRevision, openOnboarding, item.RowVersion, detail ? item.Tasks.OrderBy(x => x.Order)
                .Select(x => new ClearanceView(x.Id, x.Name, x.Instructions, x.Responsibility.ToString(), x.AssigneeId,
                    roster.GetValueOrDefault(x.AssigneeId)?.Name, x.DueDate, x.Mandatory, x.Verification.ToString())).ToArray() : []);
}
