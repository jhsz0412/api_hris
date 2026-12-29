using Onboarding.Domain;

namespace Onboarding.Application;

public sealed record OnboardingTransition(string Action, string? Remarks, byte[] RowVersion);
public sealed record OnboardingOverview(int Awaiting, int Active, int Completed, int PendingTasks, int OverdueTasks,
    OverviewRecord[] Approaching);
public sealed record OverviewRecord(Guid Id, string? EmployeeName, DateOnly TargetDate, int PendingTasks);

public sealed partial class EmployeeOnboardingService
{
    public async Task<OnboardingOverview> OverviewAsync(CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.Read, false).CompanyId;
        var roster = (await sources.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        var today = await sources.TodayAsync(company, ct);
        var all = await records.ListAsync(company, ct, includeTasks: true);
        var active = all.Where(x => x.Active).ToArray();
        var handled = all.Where(x => x.OfferId.HasValue).Select(x => x.OfferId!.Value).ToHashSet();
        var activeEmployees = active.Select(x => x.EmployeeId).ToHashSet();
        var awaiting = (await sources.HiresAsync(company, ct)).Count(x => !handled.Contains(x.OfferId) &&
            !activeEmployees.Contains(x.EmployeeId) && roster.GetValueOrDefault(x.EmployeeId)?.Eligible == true);
        var approaching = new List<OverviewRecord>();
        var overdue = 0;
        var pending = 0;
        foreach (var record in active)
        {
            var source = await CheckReadinessAsync(record, ct);
            var view = View(record, roster, true, today, source);
            var open = view.TotalTasks - view.CompletedTasks - view.WaivedTasks;
            pending += open;
            overdue += view.Tasks.Count(x => x.Overdue);
            if (record.TargetDate >= today && record.TargetDate.DayNumber - today.DayNumber <= 7)
                approaching.Add(new(record.Id, view.EmployeeName, record.TargetDate, open));
        }
        return new(awaiting, active.Length, all.Count(x => x.Status == OnboardingStatus.Completed), pending, overdue,
            approaching.OrderBy(x => x.TargetDate).ThenBy(x => x.EmployeeName).ToArray());
    }

    public async Task<RecordView> TransitionAsync(Guid id, OnboardingTransition input, CancellationToken ct)
    {
        var actor = access.Require(OnboardingPermissions.Manage, true);
        var record = await records.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        record.RequireVersion(input.RowVersion);
        var now = clock.GetUtcNow().UtcDateTime;
        switch (input.Action)
        {
            case "complete":
                var source = await CheckReadinessAsync(record, ct);
                record.Complete(source.Meets, actor.UserId, now, input.Remarks);
                break;
            case "reopen":
                if ((await records.ListAsync(actor.CompanyId, ct)).Any(x => x.EmployeeId == record.EmployeeId && x.Active && x.Id != id))
                    throw new InvalidOperationException("Another onboarding record is currently active for this employment.");
                record.Reopen(actor.UserId, now, input.Remarks);
                break;
            case "cancel":
                record.Cancel(actor.UserId, now, input.Remarks);
                break;
            default:
                throw new ArgumentException("Select a valid onboarding action.");
        }
        await records.SaveAsync(ct);
        return await DetailViewAsync(record, (await sources.EmployeesAsync(actor.CompanyId, ct)).ToDictionary(x => x.Id), false, ct);
    }

    private Task<SourceReadiness> CheckReadinessAsync(OnboardingRecord record, CancellationToken ct) =>
        record.Active && record.Tasks.Any(x => x.RequiresSource && x.Status != OnboardingTaskStatus.Waived)
            ? readiness.CheckAsync(record, ct) : Task.FromResult(SourceReadiness.Empty);
}
