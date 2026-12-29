using Onboarding.Domain;

namespace Onboarding.Application;

public sealed record TaskAction(string Action, string? Remarks, Guid? AssignedEmployeeId, byte[] RowVersion);
public sealed record TaskHistoryView(Guid? TaskId, string Action, Guid ActorUserId, DateTime AtUtc, string? Remarks);
public sealed record SourceReadiness(bool Contract, bool Account, IReadOnlySet<Guid> Documents)
{
    public static SourceReadiness Empty { get; } = new(false, false, new HashSet<Guid>());

    public bool Meets(OnboardingTask task) => task.Verification switch
    {
        TaskVerification.Contract => Contract,
        TaskVerification.Account => Account,
        TaskVerification.DocumentRequirement => task.DocumentTypeId is Guid id && Documents.Contains(id),
        _ => false
    };
}

public interface IOnboardingReadiness
{
    Task<SourceReadiness> CheckAsync(OnboardingRecord record, CancellationToken ct);
}

public sealed partial class EmployeeOnboardingService
{
    public async Task<RecordView> ChangeTaskAsync(Guid id, Guid taskId, TaskAction input, CancellationToken ct)
    {
        var changeManagement = input.Action is "reassign" or "waive";
        var actor = access.Require(changeManagement ? OnboardingPermissions.Manage : OnboardingPermissions.Act, true);
        var record = await records.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        record.RequireEditable(input.RowVersion);
        var task = record.Tasks.SingleOrDefault(x => x.Id == taskId) ?? throw new KeyNotFoundException();
        if (!changeManagement && actor.EmployeeId != task.AssignedEmployeeId &&
            !access.Has(OnboardingPermissions.Manage, true)) throw new UnauthorizedAccessException();

        var roster = (await sources.EmployeesAsync(actor.CompanyId, ct)).ToDictionary(x => x.Id);
        var now = clock.GetUtcNow().UtcDateTime;
        switch (input.Action)
        {
            case "reassign":
                if (input.AssignedEmployeeId is not Guid assignee || !roster.TryGetValue(assignee, out var employee) || !employee.Eligible)
                    throw new ArgumentException("Select an eligible company employment.");
                task.Reassign(assignee);
                break;
            case "start":
                task.Start();
                break;
            case "complete":
                if (task.Verification == TaskVerification.Acknowledgment)
                    throw new InvalidOperationException("The onboarded employee must acknowledge this task.");
                var ready = !task.RequiresSource || (await readiness.CheckAsync(record, ct)).Meets(task);
                task.Complete(actor.UserId, now, input.Remarks, ready);
                break;
            case "waive":
                var lostSource = task.RequiresSource && task.Status == OnboardingTaskStatus.Completed &&
                    !(await CheckReadinessAsync(record, ct)).Meets(task);
                task.Waive(actor.UserId, now, input.Remarks, lostSource);
                break;
            default:
                throw new ArgumentException("Select a valid task action.");
        }
        record.RecordTaskChange(task, input.Action, actor.UserId, now, input.Remarks);
        await records.SaveAsync(ct);
        return await DetailViewAsync(record, roster, false, ct);
    }

    private async Task<RecordView> DetailViewAsync(OnboardingRecord record,
        IReadOnlyDictionary<Guid, OnboardingEmployment> roster, bool self, CancellationToken ct)
    {
        var today = await sources.TodayAsync(record.CompanyId, ct);
        var source = await CheckReadinessAsync(record, ct);
        return View(record, roster, true, today, source, self);
    }
}
