using Approvals.Application;
using Offboarding.Domain;

namespace Offboarding.Application;

public sealed record OffboardingEmployment(Guid Id, string Name, Guid DepartmentId, Guid PositionId, Guid? SupervisorId,
    DateOnly StartDate, bool Eligible);
public sealed record SeparationSourceOption(Guid Id, string Name);
public sealed record SeparationOptions(OffboardingEmployment[] Employees, Choice[] Reasons, DateOnly Today,
    IReadOnlyDictionary<Guid, int> NoticeDays);
public sealed record DocumentOption(Guid Id, Guid VersionId, string Name);
public sealed record SourceOptions(SeparationSourceOption[] Contracts, SeparationSourceOption[] DisciplinaryActions, DocumentOption[] Documents);
public interface ISeparationDirectory
{
    Task<DateOnly> TodayAsync(Guid company, CancellationToken ct);
    Task<OffboardingEmployment[]> EmployeesAsync(Guid company, CancellationToken ct);
    Task<Choice[]> ReasonsAsync(Guid company, CancellationToken ct);
    Task<SourceOptions> SourcesAsync(Guid company, Guid employee, bool self, CancellationToken ct);
    int NoticeDays(Guid company, Guid reason);
    Task ValidateReferencesAsync(Guid company, Guid employee, SeparationReferences references, bool self, CancellationToken ct);
    bool IsVoluntary(Guid reasonId);
}

public interface ISeparationRepository
{
    Task<SeparationRequest[]> ListAsync(Guid company, Guid? employee, CancellationToken ct);
    Task<SeparationRequest?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<(Guid Company, Guid Id)[]> DueAsync(DateTime now, CancellationToken ct);
    void Add(SeparationRequest item);
    Task SaveAsync(CancellationToken ct);
}

public sealed record SeparationInput(Guid EmployeeId, Guid ReasonId, string Reason, string? ConfidentialRemarks,
    DateOnly LastWorkingDay, DateOnly EffectiveDate, SeparationReferences? References, byte[]? RowVersion);
public sealed record SeparationCommand(string Action, string? Remarks, byte[] RowVersion);
public sealed record SeparationView(Guid Id, Guid EmployeeId, string? EmployeeName, bool EmployeeInitiated, Guid ReasonId,
    string Reason, string? ConfidentialRemarks, DateOnly Requested, DateOnly LastWorkingDay, DateOnly EffectiveDate,
    string Status, bool DulyAuthorized, Guid? ApprovalId, byte[] RowVersion, SeparationReferences? References,
    SeparationEvent[] History);

public sealed class SeparationRequestService(ISeparationRepository repository, IOffboardingAccess access,
    ISeparationDirectory directory, SeparationApprovalProcessor processor, IApprovalConsumerService approvals, TimeProvider clock)
{
    public async Task<SeparationView[]> ListAsync(bool self, CancellationToken ct)
    {
        var actor = Require(self, false);
        var roster = self ? new Dictionary<Guid, string>() :
            (await directory.EmployeesAsync(actor.CompanyId, ct)).ToDictionary(x => x.Id, x => x.Name);
        var confidential = !self && access.Has(OffboardingPermissions.Confidential, false);
        return (await repository.ListAsync(actor.CompanyId, self ? actor.EmployeeId : null, ct))
            .Select(x => View(x, roster.GetValueOrDefault(x.EmployeeId), confidential, false)).ToArray();
    }

    public async Task<SeparationOptions> OptionsAsync(bool self, CancellationToken ct)
    {
        var actor = Require(self, false, !self);
        var employees = await directory.EmployeesAsync(actor.CompanyId, ct);
        var reasons = await directory.ReasonsAsync(actor.CompanyId, ct);
        return new(employees.Where(x => x.Eligible && (!self || x.Id == actor.EmployeeId)).ToArray(),
            reasons.Where(x => !self || directory.IsVoluntary(x.Id)).ToArray(), await directory.TodayAsync(actor.CompanyId, ct),
            reasons.ToDictionary(x => x.Id, x => directory.NoticeDays(actor.CompanyId, x.Id)));
    }

    public async Task<SourceOptions> SourcesAsync(Guid? employee, bool self, CancellationToken ct)
    {
        var actor = Require(self, false, true);
        return await directory.SourcesAsync(actor.CompanyId, self ? actor.EmployeeId!.Value :
            employee ?? throw new ArgumentException("Select an employment."), self, ct);
    }

    public async Task<SeparationView> DetailAsync(Guid id, bool self, CancellationToken ct)
    {
        var actor = Require(self, false);
        var item = await FindAsync(actor, id, self, false, ct);
        return View(item, null, !self && access.Has(OffboardingPermissions.Confidential, false), true);
    }

    public async Task<ApprovalConsumerStatus?> ProgressAsync(Guid id, bool self, CancellationToken ct)
    {
        var item = await FindAsync(Require(self, false), id, self, false, ct);
        return item.SubmissionKey.HasValue ? await approvals.GetStatusAsync(SeparationApprovalSource.Cycle(item), ct) : null;
    }

    public async Task<SeparationView> SaveAsync(Guid? id, SeparationInput input, bool self, CancellationToken ct)
    {
        var actor = Require(self, true, true);
        var item = id is Guid key ? await FindAsync(actor, key, self, true, ct) : null;
        item?.CheckVersion(input.RowVersion);
        if (self && (!directory.IsVoluntary(input.ReasonId) || input.ConfidentialRemarks is not null ||
            input.References is { ContractId: not null } or { DisciplinaryActionId: not null }))
            throw new UnauthorizedAccessException();
        var confidential = !self && access.Has(OffboardingPermissions.Confidential, true);
        if (!confidential && input.ConfidentialRemarks is not null) throw new UnauthorizedAccessException();
        var employeeId = self ? actor.EmployeeId!.Value : input.EmployeeId;
        if (item is not null && item.EmployeeId != employeeId) throw new ArgumentException("The employment cannot be reassigned.");
        var employee = await EligibleAsync(actor.CompanyId, employeeId, ct);
        if (!(await directory.ReasonsAsync(actor.CompanyId, ct)).Any(x => x.Id == input.ReasonId))
            throw new ArgumentException("Select an available separation type.");
        var refs = input.References ?? new(null, null, null, null);
        await directory.ValidateReferencesAsync(actor.CompanyId, employeeId, refs, self, ct);
        item ??= new(actor.CompanyId, employeeId, self, await directory.TodayAsync(actor.CompanyId, ct));
        item.Edit(input.ReasonId, input.Reason, confidential ? input.ConfidentialRemarks : item.ConfidentialRemarks,
            input.LastWorkingDay, input.EffectiveDate, employee.StartDate, refs, actor.UserId, clock.GetUtcNow().UtcDateTime);
        if (!id.HasValue) repository.Add(item);
        await repository.SaveAsync(ct);
        return View(item, employee.Name, confidential, true);
    }

    public async Task<SeparationView> CommandAsync(Guid id, SeparationCommand input, bool self, CancellationToken ct)
    {
        var actor = Require(self, true, true);
        var item = await FindAsync(actor, id, self, true, ct);
        item.CheckVersion(input.RowVersion);
        var now = clock.GetUtcNow().UtcDateTime;
        switch (input.Action)
        {
            case "submit":
                await EligibleAsync(actor.CompanyId, item.EmployeeId, ct);
                await directory.ValidateReferencesAsync(actor.CompanyId, item.EmployeeId, item.References(), self, ct);
                item.Submit(actor.UserId, now);
                break;
            case "confirm" when !self:
                item.Confirm(actor.UserId, input.Remarks, now);
                break;
            case "return" when !self:
                item.RequestClosure(SeparationState.Returned, actor.UserId, input.Remarks, now);
                break;
            case "cancel" when !self:
                item.RequestClosure(SeparationState.Cancelled, actor.UserId, input.Remarks, now);
                break;
            case "withdraw" when self:
                item.RequestClosure(SeparationState.Withdrawn, actor.UserId, input.Remarks, now);
                break;
            default:
                throw new UnauthorizedAccessException();
        }
        await repository.SaveAsync(ct);
        if (item.NextAttemptUtc.HasValue)
        {
            await processor.ProcessAsync(actor.CompanyId, item.Id, ct);
            item = await FindAsync(actor, id, self, false, ct);
        }
        return View(item, null, !self && access.Has(OffboardingPermissions.Confidential, false), true);
    }

    private OffboardingActor Require(bool self, bool write, bool manage = false)
    {
        var actor = access.Require(self ? OffboardingPermissions.Own :
            manage ? OffboardingPermissions.RequestsManage : OffboardingPermissions.RequestsRead, write);
        if (self && !actor.EmployeeId.HasValue) throw new UnauthorizedAccessException();
        return actor;
    }

    private async Task<OffboardingEmployment> EligibleAsync(Guid company, Guid employee, CancellationToken ct) =>
        (await directory.EmployeesAsync(company, ct)).SingleOrDefault(x => x.Id == employee && x.Eligible)
            ?? throw new ArgumentException("Select an eligible employment in this company.");

    private async Task<SeparationRequest> FindAsync(OffboardingActor actor, Guid id, bool self, bool track, CancellationToken ct)
    {
        var item = await repository.FindAsync(actor.CompanyId, id, track, ct);
        if (item is null || self && (item.EmployeeId != actor.EmployeeId || track && !item.EmployeeInitiated))
            throw new KeyNotFoundException();
        return item;
    }

    private static SeparationView View(SeparationRequest x, string? employee, bool confidential, bool detail) =>
        new(x.Id, x.EmployeeId, employee, x.EmployeeInitiated, x.ReasonId, x.Reason, confidential ? x.ConfidentialRemarks : null,
            x.Requested, x.LastWorkingDay, x.EffectiveDate, x.Status.ToString(), x.DulyAuthorized, x.ApprovalId, x.RowVersion,
            detail ? confidential ? x.References() : new(null, null, x.EmployeeInitiated ? x.DocumentId : null,
                x.EmployeeInitiated ? x.DocumentVersionId : null) : null,
            detail ? x.History.OrderByDescending(e => e.AtUtc).Select(e => confidential ? e : e with { Remarks = null, ActorUserId = null }).ToArray() : []);
}
