using Onboarding.Domain;

namespace Onboarding.Application;

public sealed partial class EmployeeOnboardingService
{
    public async Task<RecordView[]> MineAsync(CancellationToken ct)
    {
        var (actor, employee) = RequireEmployee(false);
        var own = await records.ForEmploymentAsync(actor.CompanyId, employee, ct);
        var views = new List<RecordView>();
        foreach (var record in own)
            views.Add(await DetailViewAsync(record, new Dictionary<Guid, OnboardingEmployment>(), true, ct));
        return views.ToArray();
    }

    public async Task<RecordView> ChangeMyTaskAsync(Guid id, Guid taskId, TaskAction input, CancellationToken ct)
    {
        var (actor, employee) = RequireEmployee(true);
        var record = await records.FindAsync(actor.CompanyId, id, true, ct);
        if (record is null || record.EmployeeId != employee) throw new KeyNotFoundException();
        var task = record.Tasks.SingleOrDefault(x => x.Id == taskId) ?? throw new KeyNotFoundException();
        if (task.AssignedEmployeeId != employee || task.Responsibility != TaskResponsibility.Employee ||
            task.Verification is not (TaskVerification.Manual or TaskVerification.Acknowledgment))
            throw new UnauthorizedAccessException();
        record.RequireEditable(input.RowVersion);

        var now = clock.GetUtcNow().UtcDateTime;
        switch (input.Action)
        {
            case "start" when task.Verification == TaskVerification.Manual:
                task.Start();
                break;
            case "complete" when task.Verification == TaskVerification.Manual:
            case "acknowledge" when task.Verification == TaskVerification.Acknowledgment:
                task.Complete(actor.UserId, now, input.Remarks, true);
                break;
            default:
                throw new UnauthorizedAccessException();
        }
        record.RecordTaskChange(task, input.Action, actor.UserId, now, input.Remarks);
        await records.SaveAsync(ct);
        return await DetailViewAsync(record, new Dictionary<Guid, OnboardingEmployment>(), true, ct);
    }

    private (OnboardingActor Actor, Guid Employee) RequireEmployee(bool write)
    {
        var actor = access.Require(OnboardingPermissions.Own, write);
        return (actor, actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }
}
