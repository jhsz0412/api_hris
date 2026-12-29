using Offboarding.Domain;

namespace Offboarding.Application;

public sealed partial class OffboardingCaseService
{
    public async Task<OffboardingView[]> MineAsync(CancellationToken ct)
    {
        var (actor, employee) = RequireEmployee(false);
        var listed = await cases.ListAsync(actor.CompanyId, employee, true, ct);
        var views = new List<OffboardingView>(listed.Length);
        foreach (var row in listed)
        {
            var item = await cases.FindAsync(actor.CompanyId, row.Id, false, ct) ?? throw new KeyNotFoundException();
            views.Add(await DetailViewAsync(item, ct, true));
        }
        return views.ToArray();
    }

    public async Task<OffboardingView> ChangeMyTaskAsync(Guid id, Guid taskId, TaskAction input, CancellationToken ct)
    {
        var (actor, employee) = RequireEmployee(true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct);
        if (item is null || item.EmployeeId != employee) throw new KeyNotFoundException();
        item.RequireEditable(input.RowVersion);
        var task = item.Tasks.SingleOrDefault(x => x.Id == taskId) ?? throw new KeyNotFoundException();
        if (task.AssigneeId != employee || task.Responsibility != TaskResponsibility.Employee ||
            task.Verification is not (TaskVerification.Manual or TaskVerification.Acknowledgment))
            throw new UnauthorizedAccessException();

        var action = input.Action?.Trim().ToLowerInvariant();
        var now = clock.GetUtcNow().UtcDateTime;
        switch (action)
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
        item.RecordTaskChange(task, action!, actor.UserId, now, input.Remarks);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct, true);
    }

    public async Task<OffboardingView> SaveMyExitInterviewAsync(Guid id, ExitInterviewInput input, CancellationToken ct)
    {
        var action = input.Action?.Trim().ToLowerInvariant();
        if (action is not ("draft" or "submit")) throw new ArgumentException("Select a valid exit interview action.");
        var (actor, employee) = RequireEmployee(true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct);
        if (item is null || item.EmployeeId != employee) throw new KeyNotFoundException();
        if (item.Status == OffboardingCaseState.Cancelled)
            throw new InvalidOperationException("A cancelled offboarding case cannot record an exit interview.");
        var now = clock.GetUtcNow().UtcDateTime;
        var fields = Fields(input);
        if (item.ExitInterview is null)
        {
            var interview = item.NewExitInterview();
            interview.CheckVersion(input.RowVersion, false);
            interview.SaveByEmployee(fields, action, actor.UserId, now);
            item.AttachExitInterview(interview);
            cases.AddInterview(interview);
        }
        else
        {
            item.ExitInterview.CheckVersion(input.RowVersion, true);
            item.ExitInterview.SaveByEmployee(fields, action, actor.UserId, now);
        }
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct, true);
    }

    public async Task<OffboardingView> SaveExitInterviewAsync(Guid id, ExitInterviewInput input, CancellationToken ct)
    {
        var action = input.Action?.Trim().ToLowerInvariant();
        if (action is not ("draft" or "record" or "review" or "close"))
            throw new ArgumentException("Select a valid exit interview action.");
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var confidential = access.Has(OffboardingPermissions.Confidential, true);
        if (!confidential && input.HrNotes is not null) throw new UnauthorizedAccessException();
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        var now = clock.GetUtcNow().UtcDateTime;
        if (item.ExitInterview is null)
        {
            if (action is "review" or "close")
                throw new InvalidOperationException("No exit interview exists for this offboarding case.");
            var created = item.NewExitInterview();
            created.CheckVersion(input.RowVersion, false);
            created.SaveByHr(Fields(input), action, actor.UserId, now, input.HrNotes, confidential);
            item.AttachExitInterview(created);
            cases.AddInterview(created);
        }
        else
        {
            item.ExitInterview.CheckVersion(input.RowVersion, true);
            item.ExitInterview.SaveByHr(action is "review" or "close" ? null : Fields(input), action, actor.UserId,
                now, input.HrNotes, confidential);
        }
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    private static ExitInterviewFields Fields(ExitInterviewInput input) => new(input.InterviewDate, input.Interviewer,
        input.Reason, input.WhatWentWell, input.WhatCouldImprove, input.Suggestions, input.OverallRating,
        input.ManagementRating, input.WorkEnvironmentRating, input.Comments);

    private (OffboardingActor Actor, Guid Employee) RequireEmployee(bool write)
    {
        var actor = access.Require(OffboardingPermissions.Own, write);
        return (actor, actor.EmployeeId ?? throw new UnauthorizedAccessException());
    }
}
