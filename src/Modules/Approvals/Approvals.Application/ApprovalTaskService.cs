using Approvals.Domain;
using Organization.Application.Interfaces;

namespace Approvals.Application;

public sealed class ApprovalTaskService(IApprovalExecutionAccess access, IApprovalExecutionRepository requests,
    IApprovalOrganizationDirectory organization, TimeProvider clock)
{
    public Task<ApprovalDecisionResult> DecideAsync(Guid requestId, Guid taskId, ApprovalDecision decision,
        string? comment, CancellationToken ct)
    {
        var rights = access.RequireCompany(write: true);
        if (!rights.CanDecide) throw new UnauthorizedAccessException("Task decision permission is required.");
        var actor = rights.Actor;
        var employeeId = RequireEmployment(actor);
        var normalized = ApprovalTask.NormalizeDecisionComment(decision, comment);

        return requests.ChangeRequestAsync<ApprovalDecisionResult>(actor.CompanyId, requestId, async () =>
        {
            var request = await GetAsync(actor.CompanyId, requestId, track: true, ct);
            var level = request.Levels.SingleOrDefault(level => level.Tasks.Any(task => task.Id == taskId))
                ?? throw new KeyNotFoundException("Approval task not found.");
            var task = level.Tasks.Single(task => task.Id == taskId);
            if (task.ApproverEmployeeId != employeeId) throw new UnauthorizedAccessException("The approval task belongs to another employment.");

            var now = clock.GetUtcNow().UtcDateTime;
            var employments = await EmploymentsAsync(actor.CompanyId, now, [employeeId, request.ApplicantEmployeeId], ct);
            var approver = RequireEligible(employments, employeeId);
            if (!level.AllowSelfApprovalSnapshot && (employeeId == request.ApplicantEmployeeId ||
                !employments.TryGetValue(request.ApplicantEmployeeId, out var applicant) || approver.PersonId == applicant.PersonId))
                throw new UnauthorizedAccessException("Self-approval is disabled for this level.");

            var decisionStatus = decision == ApprovalDecision.Approve ? ApprovalTaskStatus.Approved : ApprovalTaskStatus.Rejected;
            if (task.Status is ApprovalTaskStatus.Approved or ApprovalTaskStatus.Rejected)
            {
                if (task.Status != decisionStatus || task.Comment != normalized)
                    throw new InvalidOperationException("A different decision is already recorded for this task.");
                return new(ApprovalExecutionHistory.Receipt(request), task.Id, task.Status, IsReplay: true);
            }

            var previous = request.Levels.ToDictionary(item => item.Id, item => item.Status);
            request.RecordDecision(task.Id, employeeId, decision, now, normalized);
            var history = History(request, actor, now);
            history.Record(decision == ApprovalDecision.Approve ? ApprovalEventType.TaskApproved : ApprovalEventType.TaskRejected,
                task.Id, level.LevelNumber);
            history.RecordLevelChanges(previous);
            history.RecordOutcome();
            return new(ApprovalExecutionHistory.Receipt(request), task.Id, task.Status, IsReplay: false);
        }, ct);
    }

    public Task<ApprovalRequestReceipt> CancelAsync(Guid requestId, CancellationToken ct)
    {
        var rights = access.RequireCompany(write: true);
        if (!rights.CanCancelOwn && !rights.CanCancelAny) throw new UnauthorizedAccessException("Request cancellation permission is required.");
        var actor = rights.Actor;
        var employeeId = rights.CanCancelAny ? actor.EmployeeId : RequireEmployment(actor);
        return requests.ChangeRequestAsync(actor.CompanyId, requestId, async () =>
        {
            var request = await GetAsync(actor.CompanyId, requestId, track: true, ct);
            if (!rights.CanCancelAny && employeeId != request.ApplicantEmployeeId) throw new UnauthorizedAccessException();

            var now = clock.GetUtcNow().UtcDateTime;
            if (employeeId is Guid id)
                RequireEligible(await EmploymentsAsync(actor.CompanyId, now, [id], ct), id);
            ApprovalExecutionHistory.Cancel(requests, request, actor.CorrelationId, actor.UserId, actor.EmployeeId, now);
            return ApprovalExecutionHistory.Receipt(request);
        }, ct);
    }

    public async Task<ApprovalExecutionState> GetStateAsync(Guid requestId, CancellationToken ct)
    {
        var rights = access.RequireCompany(write: false);
        if (!rights.CanDecide && !rights.CanCancelOwn && !rights.CanCancelAny)
            throw new UnauthorizedAccessException("Approval request access is required.");
        var actor = rights.Actor;
        var employeeId = rights.CanCancelAny ? actor.EmployeeId : RequireEmployment(actor);
        var request = await GetAsync(actor.CompanyId, requestId, track: false, ct);
        if (!rights.CanCancelAny && !(rights.CanCancelOwn && request.ApplicantEmployeeId == employeeId) &&
            !(rights.CanDecide && request.Levels.Any(level => level.Tasks.Any(task => task.ApproverEmployeeId == employeeId))))
            throw new UnauthorizedAccessException();

        return (await DescribeAsync(request, employeeId, [], ct)).State;
    }

    internal async Task<(ApprovalExecutionState State, Dictionary<Guid, ApprovalOrganizationEmployment> Employments)> DescribeAsync(
        ApprovalRequest request, Guid? employeeId, IEnumerable<Guid> relatedEmployments, CancellationToken ct)
    {
        var targets = request.Levels.SelectMany(level => level.Tasks).Where(IsUnfinished).Select(task => task.ApproverEmployeeId);
        var employeeIds = (employeeId is Guid id ? targets.Append(id) : targets).Union(relatedEmployments).ToArray();
        var employments = await EmploymentsAsync(request.CompanyId, clock.GetUtcNow().UtcDateTime, employeeIds, ct);
        if (employeeId is Guid viewer) RequireEligible(employments, viewer);
        var levels = request.Levels.OrderBy(level => level.LevelNumber).Select(level =>
        {
            var tasks = level.Tasks.Select(task =>
                new ApprovalTaskState(task.Id, task.ApproverEmployeeId, task.Status, IsUnfinished(task) &&
                    (!employments.TryGetValue(task.ApproverEmployeeId, out var approver) || !approver.IsEligible))).ToArray();
            var blocked = level.Status is ApprovalLevelStatus.Active or ApprovalLevelStatus.Waiting &&
                (level.CompletionRuleSnapshot == ApprovalCompletionRule.AllRequired
                    ? tasks.Any(task => task.IsUnavailable)
                    : !tasks.Any(task => !task.IsUnavailable && task.Status is (ApprovalTaskStatus.Pending or ApprovalTaskStatus.Waiting)));
            return new ApprovalLevelState(level.LevelNumber, level.NameSnapshot, level.CompletionRuleSnapshot, level.Status, blocked, tasks);
        }).ToArray();
        return (new(ApprovalExecutionHistory.Receipt(request), request.ApprovalModeSnapshot, request.SubmittedAtUtc,
            request.CompletedAtUtc, levels.Any(level => level.IsBlocked && level.Status == ApprovalLevelStatus.Active), levels), employments);
    }

    private static bool IsUnfinished(ApprovalTask task) => task.Status is ApprovalTaskStatus.Pending or ApprovalTaskStatus.Waiting;

    private async Task<Dictionary<Guid, ApprovalOrganizationEmployment>> EmploymentsAsync(Guid companyId, DateTime now,
        Guid[] ids, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(companyId, ct));
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        return (await organization.EmploymentsAsync(companyId, date, ids, ct)).ToDictionary(employee => employee.EmployeeId);
    }

    private static Guid RequireEmployment(ApprovalActor actor) =>
        actor.EmployeeId is Guid employeeId && employeeId != Guid.Empty ? employeeId :
            throw new UnauthorizedAccessException("An eligible company employment is required.");

    private static ApprovalOrganizationEmployment RequireEligible(
        IReadOnlyDictionary<Guid, ApprovalOrganizationEmployment> employments, Guid employeeId) =>
        employments.TryGetValue(employeeId, out var employee) && employee.IsEligible && employee.PersonId != Guid.Empty ? employee :
            throw new UnauthorizedAccessException("An eligible company employment is required.");

    private async Task<ApprovalRequest> GetAsync(Guid companyId, Guid requestId, bool track, CancellationToken ct) =>
        await requests.GetRequestAsync(companyId, requestId, track, ct) ?? throw new KeyNotFoundException("Approval request not found.");

    private ApprovalExecutionHistory History(ApprovalRequest request, ApprovalActor actor, DateTime now) =>
        new(requests, request, actor.CorrelationId, actor.UserId, actor.EmployeeId, now);
}
