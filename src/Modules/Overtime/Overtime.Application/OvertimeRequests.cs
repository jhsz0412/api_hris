using System.Security.Cryptography;
using System.Text.Json;
using Overtime.Domain;

namespace Overtime.Application;

public static partial class OvertimePermissions
{
    public const string RequestsRead = "overtime.requests.read";
    public const string RequestsManage = "overtime.requests.manage";
    public const string ExceptionsManage = "overtime.exceptions.manage";
    public const string RequestsReview = "overtime.requests.review";
    public const string SelfOwn = "overtime.self.own";
}

public sealed record OvertimeEmployeeChoice(Guid Id, string Number, string Name);
public sealed record OvertimeEvidenceChoice(Guid DocumentId, Guid VersionId, string Name);
public sealed record OvertimeDraft(Guid EmployeeId, DateOnly WorkDate, DateTime Start, DateTime End,
    int UnpaidBreakMinutes, bool PreferCto, string? Reason, string? ExceptionReason, OvertimeEvidence[]? Evidence);
public sealed record OvertimeDraftWrite(Guid OperationId, int Version, OvertimeDraft Draft);
public sealed record OvertimeAction(Guid OperationId, int Version);
public sealed record OvertimeReviewAction(Guid OperationId, int Version, string Reason);
public sealed record OvertimePartialApproval(Guid OperationId, int Version, DateTime Start, DateTime End,
    int UnpaidBreakMinutes, string Reason);
public sealed record OvertimeIssue(string Message, bool CanOverride);
public sealed record OvertimePreview(OvertimePlan Plan, OvertimeIssue[] Issues, bool CanAuthorizeException);
public sealed record OvertimeRequestHistory(int Version, string Action, OvertimeRequestState State, DateTimeOffset OccurredAt);
public sealed record OvertimeRequestView(Guid Id, DateOnly WorkDate, OvertimeRequestState State, int Version,
    OvertimePlan Plan, string? Reason, string? ExceptionReason, string[] Exceptions, OvertimeEvidence[] Evidence,
    OvertimeRequestHistory[] History, Guid? ApprovalRequestId, OvertimeRequestState? ReviewTarget,
    OvertimeAuthorization? Authorization, bool AllowsPartialApproval, string? ReviewReason, MyOvertimeActivityRow? Progress = null);
public sealed record OvertimeRequestRow(Guid Id, Guid EmployeeId, string EmployeeName, string EmployeeNumber,
    DateOnly WorkDate, OvertimeRequestState State, int RequestedMinutes);

public interface IOvertimeRequestDirectory
{
    Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct);
    Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct);
    Task<string> TimeZoneAsync(Guid company, CancellationToken ct);
    Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct);
    Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct);
    Task<bool> LeaveConflictAsync(Guid company, Guid employee, DateOnly workDate, OvertimeWindow window,
        TimeZoneInfo zone, CancellationToken ct);
    Task<bool> AttendanceConflictAsync(Guid company, Guid employee, DateOnly workDate, OvertimeWindow window,
        CancellationToken ct) => Task.FromResult(false);
    Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid employee, CancellationToken ct);
}

public partial interface IOvertimeStore
{
    Task<OvertimeRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<OvertimeRequest[]> RequestsAsync(Guid company, Guid[] visible, DateOnly? from, DateOnly? to,
        OvertimeRequestState? state, int offset, CancellationToken ct);
    Task<OvertimeRequest[]> ConflictsAsync(Guid company, Guid employee, Guid? ignore, DateOnly from, DateOnly to, CancellationToken ct);
    Task<OvertimeRequestEvent[]> EventsAsync(Guid company, Guid request, CancellationToken ct);
    void Add(OvertimeRequest request);
    void Add(OvertimeRequestEvent entry);
}

public sealed class OvertimeRequestService(IOvertimeAccess access, IOvertimeRequestDirectory directory, IOvertimeStore store,
    OvertimeFilingValidator validator, TimeProvider clock, MyOvertimeActivity activity)
{
    public async Task<OvertimeRequestRow[]> ListAsync(DateOnly? from, DateOnly? to, OvertimeRequestState? state, int offset,
        CancellationToken ct, bool self = false, Guid? employee = null)
    {
        if (from > to || offset < 0 || state.HasValue && !Enum.IsDefined(state.Value))
            throw new ArgumentException("Select a valid date range and request status.");
        var permission = Permission(self, OvertimePermissions.RequestsRead);
        var actor = access.Require(permission, false);
        var employees = await VisibleAsync(actor, permission, ct);
        var requests = await store.RequestsAsync(actor.CompanyId, employees.Where(x => employee == null || x.Id == employee)
            .Select(x => x.Id).ToArray(), from, to, state, offset, ct);
        return requests.Select(x =>
        {
            var plan = x.Plan();
            return new OvertimeRequestRow(x.Id, x.EmployeeId, plan.Employment.Name, plan.Employment.EmployeeNumber,
                x.WorkDate, x.State, plan.RequestedMinutes);
        }).ToArray();
    }

    public Task<OvertimeEmployeeChoice[]> OptionsAsync(CancellationToken ct, bool self = false)
    {
        var permission = Permission(self, OvertimePermissions.RequestsManage);
        return VisibleAsync(access.Require(permission, false), permission, ct);
    }

    public async Task<OvertimeEvidenceChoice[]> EvidenceAsync(Guid employee, CancellationToken ct, bool self = false)
    {
        var permission = Permission(self, OvertimePermissions.RequestsManage);
        var actor = access.Require(permission, false);
        await EnsureEmployeeAsync(actor, employee, permission, ct);
        return await directory.EvidenceAsync(actor, employee, ct);
    }

    public async Task<OvertimeRequestView> GetAsync(Guid id, CancellationToken ct, bool self = false)
    {
        var permission = Permission(self, OvertimePermissions.RequestsRead);
        var actor = access.Require(permission, false);
        var record = await FindAsync(actor.CompanyId, id, false, ct);
        await EnsureEmployeeAsync(actor, record.EmployeeId, permission, ct);
        var view = await ViewAsync(record, actor, ct);
        return self ? view with { Progress = await activity.RequestProgressAsync(actor.CompanyId, id, ct) } : view;
    }

    public async Task<OvertimePreview> PreviewAsync(Guid? requestId, OvertimeDraft draft, CancellationToken ct, bool self = false)
    {
        var permission = Permission(self, OvertimePermissions.RequestsManage);
        var actor = access.Require(permission, false);
        await EnsureEmployeeAsync(actor, draft.EmployeeId, permission, ct);
        if (requestId.HasValue && (await FindAsync(actor.CompanyId, requestId.Value, false, ct)).EmployeeId != draft.EmployeeId)
            throw new KeyNotFoundException("Overtime request not found.");
        var preview = await validator.EvaluateAsync(actor, requestId, draft, ct);
        return preview with { Plan = preview.Plan with { PolicyRules = null }, CanAuthorizeException = !self && preview.CanAuthorizeException };
    }

    public Task<OvertimeRequestView> SaveAsync(Guid id, OvertimeDraftWrite input, CancellationToken ct, bool self = false)
    {
        if (id == Guid.Empty || input.OperationId == Guid.Empty) throw new ArgumentException("Operation and request IDs are required.");
        var permission = Permission(self, OvertimePermissions.RequestsManage);
        var actor = access.Require(permission, true);
        return store.WriteAsync(actor.CompanyId, async () =>
        {
            await EnsureEmployeeAsync(actor, input.Draft.EmployeeId, permission, ct);
            var record = await store.RequestAsync(actor.CompanyId, id, true, ct);
            if (record is not null && record.EmployeeId != input.Draft.EmployeeId) throw new KeyNotFoundException("Overtime request not found.");
            var history = await store.EventsAsync(actor.CompanyId, id, ct);
            var fingerprint = Fingerprint(input);
            if (record is not null && IsReplay(history, actor, input.OperationId, "DraftSaved", fingerprint))
                return ToView(record, actor, history);
            if ((record?.Version ?? 0) != input.Version) throw new InvalidOperationException("The request changed. Reload it before editing.");
            var evidence = input.Draft.Evidence ?? record?.Evidence() ?? [];
            var preview = await validator.EvaluateAsync(actor, id, input.Draft with { Evidence = evidence }, ct);
            var reason = Text(input.Draft.Reason, 2000);
            var exceptionReason = self ? null : Text(input.Draft.ExceptionReason, 1000);
            if (input.Draft.Evidence is not null)
                await validator.RequireAuthorizedEvidenceAsync(actor, input.Draft.EmployeeId, evidence, ct);
            if (record is null)
            {
                record = OvertimeRequest.Create(actor.CompanyId, id, input.Draft.EmployeeId, actor.UserId);
                store.Add(record);
            }
            record.SaveDraft(input.Draft.WorkDate, preview.Plan, reason, exceptionReason, evidence);
            return Record(record, actor, history, input.OperationId, "DraftSaved", fingerprint);
        }, ct);
    }

    public Task<OvertimeRequestView> SubmitAsync(Guid id, OvertimeAction input, CancellationToken ct, bool self = false) =>
        MutateAsync(id, input, "Submitted", async (record, actor) =>
        {
            var current = record.Plan();
            var draft = new OvertimeDraft(record.EmployeeId, record.WorkDate, current.Window.Start.DateTime,
                current.Window.End.DateTime, current.UnpaidBreakMinutes, current.PreferCto, record.Reason, record.ExceptionReason, record.Evidence());
            var result = await validator.EvaluateAsync(actor, id, draft, ct);
            var remaining = result.Issues.Where(issue => self || !issue.CanOverride || !result.CanAuthorizeException ||
                string.IsNullOrWhiteSpace(record.ExceptionReason)).ToArray();
            if (remaining.Length > 0) throw new ArgumentException(string.Join(" ", remaining.Select(x => x.Message)));
            await validator.RequireAuthorizedEvidenceAsync(actor, record.EmployeeId, draft.Evidence!, ct);
            record.Submit(result.Plan, result.Issues.Select(x => x.Message).ToArray(), Guid.NewGuid(), actor.UserId);
        }, ct, Permission(self, OvertimePermissions.RequestsManage), lockSchedule: true);

    public Task<OvertimeRequestView> WithdrawAsync(Guid id, OvertimeAction input, CancellationToken ct, bool self = false) =>
        MutateAsync(id, input, "WithdrawalRequested", (record, actor) =>
        {
            if (record.State is OvertimeRequestState.Submitted or OvertimeRequestState.UnderApproval)
                record.RequestReviewOutcome(OvertimeRequestState.Withdrawn, null, actor.UserId);
            else record.Withdraw();
            return Task.CompletedTask;
        }, ct, Permission(self, OvertimePermissions.RequestsManage));

    public Task<OvertimeRequestView> ReviewAsync(Guid id, OvertimeReviewAction input, OvertimeRequestState target, CancellationToken ct) =>
        MutateAsync(id, new(input.OperationId, input.Version), target == OvertimeRequestState.Returned ? "ReturnRequested" : "CancellationRequested",
            async (record, actor) =>
            {
                await EnsureIndependentReviewerAsync(record, actor, ct);
                if (target == OvertimeRequestState.Cancelled && (await store.VerificationHistoryAsync(actor.CompanyId, id, ct)).Length > 0)
                    throw new InvalidOperationException("Review the existing actual verification before cancelling this authorization.");
                record.RequestReviewOutcome(target, RequiredReviewReason(input.Reason), actor.UserId);
            }, ct, OvertimePermissions.RequestsReview, Fingerprint(input));

    public Task<OvertimeRequestView> ProposePartialAsync(Guid id, OvertimePartialApproval input, CancellationToken ct) =>
        MutateAsync(id, new(input.OperationId, input.Version), "PartialAuthorizationRecorded", async (record, actor) =>
        {
            await EnsureIndependentReviewerAsync(record, actor, ct);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(record.Plan().TimeZone);
            record.ProposePartial(new(OvertimeDuration.InZone(input.Start, zone), OvertimeDuration.InZone(input.End, zone)),
                input.UnpaidBreakMinutes, RequiredReviewReason(input.Reason), actor.UserId);
        }, ct, OvertimePermissions.RequestsReview, Fingerprint(input));

    private Task<OvertimeRequestView> MutateAsync(Guid id, OvertimeAction input, string action,
        Func<OvertimeRequest, OvertimeActor, Task> change, CancellationToken ct, string permission = OvertimePermissions.RequestsManage,
        string? inputFingerprint = null, bool lockSchedule = false)
    {
        if (input.OperationId == Guid.Empty) throw new ArgumentException("An operation ID is required.");
        var actor = access.Require(permission, true);
        async Task<OvertimeRequestView> Mutate()
        {
            var record = await FindAsync(actor.CompanyId, id, true, ct);
            await EnsureEmployeeAsync(actor, record.EmployeeId, permission, ct);
            var history = await store.EventsAsync(actor.CompanyId, id, ct);
            var fingerprint = inputFingerprint ?? Fingerprint(input);
            if (IsReplay(history, actor, input.OperationId, action, fingerprint)) return ToView(record, actor, history);
            if (record.Version != input.Version) throw new InvalidOperationException("The request changed. Reload it before retrying.");
            await change(record, actor);
            return Record(record, actor, history, input.OperationId, action, fingerprint);
        }
        return lockSchedule ? store.WriteWithScheduleAsync(actor.CompanyId, Mutate, ct) : store.WriteAsync(actor.CompanyId, Mutate, ct);
    }

    private OvertimeRequestView Record(OvertimeRequest record, OvertimeActor actor, OvertimeRequestEvent[] history,
        Guid operation, string action, string fingerprint)
    {
        var entry = new OvertimeRequestEvent
        {
            CompanyId = actor.CompanyId, RequestId = record.Id, OperationId = operation, ActorUserId = actor.UserId,
            Action = action, InputFingerprint = fingerprint, State = record.State, Version = record.Version, OccurredAt = clock.GetUtcNow(),
            ApprovalRequestId = record.ApprovalRequestId,
            ReviewSnapshotJson = JsonSerializer.Serialize(new { record.ReviewReason, Authorization = record.Authorization() })
        };
        store.Add(entry);
        return ToView(record, actor, [.. history, entry]);
    }

    private async Task<OvertimeRequest> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        await store.RequestAsync(company, id, track, ct) ?? throw new KeyNotFoundException("Overtime request not found.");

    private async Task EnsureEmployeeAsync(OvertimeActor actor, Guid employee, string permission, CancellationToken ct)
    {
        if (!(await VisibleAsync(actor, permission, ct)).Any(x => x.Id == employee))
            throw new KeyNotFoundException("Employment not found.");
    }

    private async Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct)
    {
        var employees = await directory.VisibleAsync(actor, permission, ct);
        return permission == OvertimePermissions.SelfOwn ? employees.Where(x => x.Id == actor.EmployeeId).ToArray() : employees;
    }

    private static string Permission(bool self, string permission) => self ? OvertimePermissions.SelfOwn : permission;

    private async Task EnsureIndependentReviewerAsync(OvertimeRequest record, OvertimeActor actor, CancellationToken ct)
    {
        if (actor.EmployeeId is not Guid reviewer || reviewer == record.EmployeeId)
            throw new UnauthorizedAccessException("An independent employee must review the overtime request.");
        var reviewerEmployment = await directory.EmploymentAsync(actor.CompanyId, reviewer, record.WorkDate, ct);
        var applicant = await directory.EmploymentAsync(actor.CompanyId, record.EmployeeId, record.WorkDate, ct);
        if (reviewerEmployment.PersonId == Guid.Empty || applicant.PersonId == reviewerEmployment.PersonId)
            throw new UnauthorizedAccessException("The applicant cannot review their own overtime request.");
    }

    private async Task<OvertimeRequestView> ViewAsync(OvertimeRequest record, OvertimeActor actor, CancellationToken ct) =>
        ToView(record, actor, await store.EventsAsync(actor.CompanyId, record.Id, ct));

    private static OvertimeRequestView ToView(OvertimeRequest record, OvertimeActor actor, OvertimeRequestEvent[] history)
    {
        var canEditEvidence = record.EmployeeId == actor.EmployeeId || record.AuthorUserId == actor.UserId;
        var plan = record.Plan();
        return new(record.Id, record.WorkDate, record.State, record.Version, plan with { PolicyRules = null }, record.Reason,
            record.AuthorUserId == actor.UserId ? record.ExceptionReason : null, record.Exceptions(), canEditEvidence ? record.Evidence() : [],
            history.Select(x => new OvertimeRequestHistory(x.Version, x.Action, x.State, x.OccurredAt)).ToArray(),
            record.ApprovalRequestId, record.ReviewTarget, record.Authorization(), plan.PolicyRules?.AllowPartialApproval == true,
            record.ReviewActorId == actor.UserId || record.State == OvertimeRequestState.Returned && record.EmployeeId == actor.EmployeeId
                ? record.ReviewReason : null);
    }

    private static bool IsReplay(OvertimeRequestEvent[] history, OvertimeActor actor, Guid operation, string action, string fingerprint)
    {
        var prior = history.SingleOrDefault(x => x.OperationId == operation);
        if (prior is null) return false;
        if (prior.ActorUserId != actor.UserId || prior.Action != action || prior.InputFingerprint != fingerprint)
            throw new InvalidOperationException("The operation ID was used for a different request change.");
        return true;
    }

    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static string? Text(string? input, int maximum) => string.IsNullOrWhiteSpace(input) ? null :
        input.Trim().Length <= maximum ? input.Trim() : throw new ArgumentException($"Enter no more than {maximum} characters.");

    private static string RequiredReviewReason(string input) => Text(input, 1000) ?? throw new ArgumentException("Enter a review reason.");
}
