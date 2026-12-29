using Performance.Domain;

namespace Performance.Application;

public interface IImprovementPlans
{
    Task<ImprovementPlan[]> ListAsync(Guid company, Guid? employee, Guid? supervisor, bool publishedOnly, CancellationToken ct);
    Task<ImprovementPlan?> FindAsync(Guid company, Guid id, CancellationToken ct);
    Task<ImprovementPlan?> FindCreationAsync(Guid company, Guid key, CancellationToken ct);
    Task<ImprovementPlanEvent[]> HistoryAsync(Guid company, Guid id, CancellationToken ct);
    void Add(ImprovementPlan plan);
    void Add(ImprovementPlanEvent audit);
    Task SaveAsync(CancellationToken ct);
}

public sealed record ImprovementPlanInput(Guid CreationKey, Guid EmployeeId, Guid SupervisorEmployeeId, Guid? FinalResultId,
    ImprovementDefinition Definition, byte[]? RowVersion);
public sealed record ImprovementPlanCommand(string Action, byte[] RowVersion, string? Remarks, ObjectiveUpdate[]? Objectives,
    DateOnly? Target, DateOnly[]? ReviewDates, ImprovementOutcome? Outcome);
public sealed record ImprovementPlanAcknowledgment(byte[] RowVersion, string? Comment);
public sealed record ImprovementPlanOption(Guid Id, string Name, Guid? SupervisorId);
public sealed record ImprovementPlanOptions(ImprovementPlanOption[] Employees, ImprovementPlanOption[] Supervisors);
public sealed record ImprovementPlanRow(Guid Id, Guid EmployeeId, string EmployeeName, string EmployeeNumber, string Title,
    Guid SupervisorEmployeeId, string SupervisorName, DateOnly Start, DateOnly Target, ImprovementPlanStatus Status, bool Overdue);
public sealed record ImprovementPlanHistory(string Action, DateTime OccurredAtUtc, string? Remarks,
    ObjectiveUpdate[] Objectives, DateOnly? PreviousTarget, DateOnly Target);
public sealed record ImprovementPlanDetail(ImprovementPlanRow Plan, ImprovementDefinition Definition, Guid? LinkedResultId,
    ImprovementOutcome? Outcome, DateTime? AcknowledgedAtUtc, bool CanAcknowledge, ImprovementPlanHistory[] History, byte[] RowVersion);

public sealed class ImprovementPlanService(IImprovementPlans plans, IFinalEvaluations finals, IPerformanceDirectory directory,
    IPerformanceAccess access, TimeProvider clock)
{
    public async Task<ImprovementPlanRow[]> ListAsync(bool self, Guid? employee, CancellationToken ct)
    {
        var actor = access.Require(self ? PerformancePermissions.Own : PerformancePermissions.PlansRead, false);
        var own = self ? actor.EmployeeId ?? throw new UnauthorizedAccessException() : employee;
        var supervisor = !self && !actor.CompanyWide ? actor.EmployeeId ?? throw new UnauthorizedAccessException() : (Guid?)null;
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        return (await plans.ListAsync(actor.CompanyId, own, supervisor, self, ct))
            .Where(x => self || x.EmployeeId != actor.EmployeeId).Select(x => Row(x, today)).ToArray();
    }

    public async Task<ImprovementPlanDetail> DetailAsync(Guid id, bool self, CancellationToken ct)
    {
        var actor = access.Require(self ? PerformancePermissions.Own : PerformancePermissions.PlansRead, false);
        var plan = await FindAsync(actor, id, self, ct);
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        var history = await plans.HistoryAsync(actor.CompanyId, id, ct);
        var linked = !self && plan.FinalResultId is Guid result &&
            (actor.CompanyWide || (await finals.FindAsync(actor.CompanyId, result, false, ct))?.ReleasedAtUtc is not null)
            ? plan.FinalResultId : null;
        return new(Row(plan, today), plan.Definition(), linked, plan.Outcome, plan.AcknowledgedAtUtc,
            self && plan.IsActive && !plan.AcknowledgedAtUtc.HasValue,
            history.Select(x => new ImprovementPlanHistory(x.Action, DateTime.SpecifyKind(x.OccurredAtUtc, DateTimeKind.Utc),
                x.Remarks, x.Objectives(), x.PreviousTarget, x.Target)).ToArray(), plan.RowVersion);
    }

    public async Task<ImprovementPlanOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PlansManage, false);
        var people = await DirectoryAsync(actor, ct);
        var choices = people.Where(x => x.Eligible).Select(x => new ImprovementPlanOption(x.Snapshot.EmployeeId,
            $"{x.Snapshot.EmployeeNumber} · {x.Snapshot.EmployeeName}", x.SupervisorId)).OrderBy(x => x.Name).ToArray();
        return new(choices.Where(x => x.Id != actor.EmployeeId && (actor.CompanyWide || x.SupervisorId == actor.EmployeeId)).ToArray(),
            choices.Where(x => actor.CompanyWide || x.Id == actor.EmployeeId).ToArray());
    }

    public async Task<PerformanceChoice[]> ResultOptionsAsync(Guid employee, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PlansManage, false);
        if (actor.EmployeeId == employee || !actor.CompanyWide &&
            !(await DirectoryAsync(actor, ct)).Any(x => x.Snapshot.EmployeeId == employee && x.SupervisorId == actor.EmployeeId))
            throw new UnauthorizedAccessException();
        return await finals.FinalizedChoicesAsync(actor.CompanyId, employee, !actor.CompanyWide, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ImprovementPlanInput input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PlansManage, true);
        ArgumentNullException.ThrowIfNull(input.Definition);
        var people = await DirectoryAsync(actor, ct);
        var employee = FindEligible(people, input.EmployeeId);
        var supervisor = FindEligible(people, input.SupervisorEmployeeId);
        if (employee.Snapshot.EmployeeId == actor.EmployeeId || supervisor.PersonId == employee.PersonId ||
            !actor.CompanyWide && (supervisor.Snapshot.EmployeeId != actor.EmployeeId || employee.SupervisorId != actor.EmployeeId))
            throw new UnauthorizedAccessException();
        if (input.FinalResultId is Guid result)
        {
            var final = await finals.FindAsync(actor.CompanyId, result, false, ct);
            if (final?.EmployeeId != input.EmployeeId || final.Status is not (PerformanceResultStatus.Finalized or PerformanceResultStatus.Released or
                PerformanceResultStatus.Acknowledged or PerformanceResultStatus.Completed) || !actor.CompanyWide && !final.ReleasedAtUtc.HasValue)
                throw new ArgumentException("Select an authorized finalized evaluation for this employment.");
        }
        ImprovementPlan plan;
        if (id is Guid key)
        {
            plan = await FindAsync(actor, key, false, ct);
            CheckVersion(plan.RowVersion, input.RowVersion);
            if (plan.EmployeeId != input.EmployeeId) throw new ArgumentException("The plan's employment cannot change.");
            plan.Edit(input.SupervisorEmployeeId, supervisor.Snapshot.EmployeeName, input.FinalResultId, input.Definition);
        }
        else
        {
            var existing = await plans.FindCreationAsync(actor.CompanyId, input.CreationKey, ct);
            if (existing is not null)
            {
                if (existing.EmployeeId != input.EmployeeId || existing.SupervisorEmployeeId != input.SupervisorEmployeeId)
                    throw new InvalidOperationException("The request key belongs to a different plan.");
                return existing.Id;
            }
            plan = new(actor.CompanyId, input.CreationKey, employee.Snapshot, input.SupervisorEmployeeId, supervisor.Snapshot.EmployeeName,
                input.FinalResultId, input.Definition);
            plans.Add(plan);
        }
        Log(plan, actor, id.HasValue ? "Plan draft updated" : "Plan drafted");
        await plans.SaveAsync(ct);
        return plan.Id;
    }

    public async Task<Guid> CommandAsync(Guid id, ImprovementPlanCommand command, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.PlansManage, true);
        var plan = await FindAsync(actor, id, false, ct);
        CheckVersion(plan.RowVersion, command.RowVersion);
        var now = clock.GetUtcNow();
        var remarks = default(string);
        var objectiveProgress = default(ObjectiveUpdate[]);
        var previous = default(DateOnly?);
        string label;
        switch (command.Action)
        {
            case "activate":
                plan.Activate(await directory.TodayAsync(actor.CompanyId, ct), now);
                label = "Plan activated";
                break;
            case "progress":
            case "review":
                remarks = PerformanceLifecycleEvent.RequiredReason(command.Remarks);
                objectiveProgress = command.Objectives ?? [];
                var count = plan.Definition().Objectives.Length;
                if (objectiveProgress.Any(x => x is null || x.Objective < 0 || x.Objective >= count ||
                    string.IsNullOrWhiteSpace(x.Progress) || x.Progress.Length > 2000) ||
                    objectiveProgress.Select(x => x.Objective).Distinct().Count() != objectiveProgress.Length)
                    throw new ArgumentException("Provide one valid progress update per selected objective.");
                plan.Progress(command.Action == "review");
                label = command.Action == "review" ? "Plan reviewed" : "Progress recorded";
                break;
            case "extend":
                remarks = PerformanceLifecycleEvent.RequiredReason(command.Remarks);
                previous = plan.TargetDate;
                plan.Extend(command.Target ?? throw new ArgumentException("Provide the extended target date."), command.ReviewDates ?? [],
                    await directory.TodayAsync(actor.CompanyId, ct));
                label = "Plan extended";
                break;
            case "complete":
                remarks = PerformanceLifecycleEvent.RequiredReason(command.Remarks);
                plan.Complete(command.Outcome ?? throw new ArgumentException("Select an outcome."), now);
                label = "Plan completed";
                break;
            case "cancel":
                remarks = PerformanceLifecycleEvent.RequiredReason(command.Remarks);
                plan.Cancel(now);
                label = "Plan cancelled";
                break;
            default:
                throw new ArgumentException("Select a valid improvement plan action.");
        }
        Log(plan, actor, label, remarks, objectiveProgress, previous);
        await plans.SaveAsync(ct);
        return id;
    }

    public async Task<Guid> AcknowledgeAsync(Guid id, ImprovementPlanAcknowledgment input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.Own, true);
        var plan = await FindAsync(actor, id, true, ct);
        if (plan.AcknowledgedAtUtc.HasValue) return plan.Id;
        CheckVersion(plan.RowVersion, input.RowVersion);
        if (input.Comment?.Length > 2000) throw new ArgumentException("Acknowledgment comments must be at most 2,000 characters.");
        plan.Acknowledge(clock.GetUtcNow());
        Log(plan, actor, "Employee acknowledged plan", input.Comment?.Trim());
        await plans.SaveAsync(ct);
        return id;
    }

    private async Task<ImprovementPlan> FindAsync(PerformanceActor actor, Guid id, bool self, CancellationToken ct)
    {
        var plan = await plans.FindAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var allowed = self ? actor.EmployeeId == plan.EmployeeId && plan.ActivatedAtUtc.HasValue :
            actor.EmployeeId != plan.EmployeeId && (actor.CompanyWide || actor.EmployeeId == plan.SupervisorEmployeeId);
        if (!allowed) throw new KeyNotFoundException();
        return plan;
    }

    private async Task<PerformanceEmployment[]> DirectoryAsync(PerformanceActor actor, CancellationToken ct) =>
        await directory.EmploymentsAsync(actor.CompanyId, await directory.TodayAsync(actor.CompanyId, ct), ct);

    private static PerformanceEmployment FindEligible(PerformanceEmployment[] people, Guid id) =>
        people.SingleOrDefault(x => x.Snapshot.EmployeeId == id && x.Eligible)
        ?? throw new ArgumentException("Select an eligible company employment.");

    private static ImprovementPlanRow Row(ImprovementPlan plan, DateOnly today) =>
        new(plan.Id, plan.EmployeeId, plan.EmployeeName, plan.EmployeeNumber, plan.Title, plan.SupervisorEmployeeId, plan.SupervisorName,
            plan.StartDate, plan.TargetDate, plan.Status, plan.IsActive && today > plan.TargetDate);

    private void Log(ImprovementPlan plan, PerformanceActor actor, string action, string? remarks = null,
        ObjectiveUpdate[]? objectives = null, DateOnly? previous = null) =>
        plans.Add(new ImprovementPlanEvent(plan, action, actor.UserId, clock.GetUtcNow(), remarks, objectives, previous));

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !supplied.SequenceEqual(current))
            throw new InvalidOperationException("The plan changed. Reload and try again.");
    }
}
