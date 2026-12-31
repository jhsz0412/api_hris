using System.Security.Cryptography;
using System.Text.Json;
using Overtime.Domain;

namespace Overtime.Application;

public static partial class OvertimePermissions
{
    public const string VerificationRead = "overtime.verification.read";
    public const string VerificationManage = "overtime.verification.manage";
    public const string VerificationReview = "overtime.verification.review";
}

public sealed record OvertimePunch(OvertimePunchReference Reference, DateTimeOffset OccurredAt, string State);
public interface IOvertimeAttendanceEvidence
{
    Task<OvertimePunch[]> ReadAsync(Guid employee, DateOnly from, DateOnly to, CancellationToken ct);
}

// Future Timekeeping producers provide authoritative intervals with a stable source key and a monotonic correction version.
public sealed record VerifiedAttendanceOvertimeInput(Guid CompanyId, Guid EmployeeId, DateOnly WorkDate, string SourceSystem,
    string SourceId, int CorrectionVersion, OvertimeWindow Interval, int UnpaidBreakMinutes);
public interface IVerifiedAttendanceOvertimeConsumer
{
    Task RecordForReviewAsync(VerifiedAttendanceOvertimeInput input, CancellationToken ct);
}

public sealed record OvertimeVerificationInput(Guid OperationId, int Version, Guid EmployeeId, DateOnly WorkDate,
    DateTime? Start, DateTime? End, int UnpaidBreakMinutes, bool NotPerformed, bool SendToReview, bool ResolveReview,
    string Remarks, OvertimeEvidence[]? Documents, OvertimePunchReference[]? Punches);
public sealed record OvertimeReopenInput(Guid OperationId, int Version, string Remarks);
public sealed record OvertimeVerificationRow(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly WorkDate, Guid? RequestId,
    int ApprovedMinutes, int VerifiedMinutes, OvertimeVerificationOutcome? Outcome);
public sealed record OvertimeVerificationView(OvertimeVerificationRow Record, int Version, OvertimeVerificationSnapshot Snapshot,
    string Remarks, DateTimeOffset RecordedAt, bool AllowsPayroll, bool AllowsCto);
public sealed record OvertimeVerificationDetail(OvertimeVerificationRow Record, OvertimePlan? Plan, OvertimeAuthorization? Authorization,
    OvertimeVerificationView[] History);

public partial interface IOvertimeStore
{
    Task<OvertimeVerificationRevision[]> VerificationHistoryAsync(Guid company, Guid id, CancellationToken ct);
    Task<OvertimeVerificationRevision[]> LatestVerificationsAsync(Guid company, Guid[] employees, DateOnly? from, DateOnly? to,
        int take, CancellationToken ct, OvertimeVerificationOutcome? outcome = null, OvertimeCompensationStatus? disposition = null);
    Task<OvertimeRequest[]> AwaitingVerificationAsync(Guid company, Guid[] employees, DateOnly? from, DateOnly? to, int take, CancellationToken ct);
    Task<bool> HasVerifiedOverlapAsync(Guid company, Guid employee, Guid ignore, OvertimeWindow window, CancellationToken ct);
    void Add(OvertimeVerificationRevision revision);
}

public sealed class OvertimeVerificationService(IOvertimeAccess access, IOvertimeStore store, IOvertimeRequestDirectory directory,
    IOvertimeAttendanceEvidence attendance, OvertimeFilingValidator evidence, TimeProvider clock)
{
    public async Task<OvertimeVerificationRow[]> QueueAsync(DateOnly? from, DateOnly? to, int offset, CancellationToken ct,
        Guid? employee = null, string? view = null)
    {
        if (offset < 0 || offset > 10000 || from > to) throw new ArgumentException("Select a valid page and date range.");
        view = string.IsNullOrWhiteSpace(view) ? null : view.Trim().ToLowerInvariant();
        if (view is not (null or "pending" or "review" or "payroll" or "reconciliation"))
            throw new ArgumentException("Select a valid verification queue status.");
        var actor = access.Require(OvertimePermissions.VerificationRead, false);
        var visible = (await directory.VisibleAsync(actor, OvertimePermissions.VerificationRead, ct))
            .Where(x => employee == null || x.Id == employee).Select(x => x.Id).ToArray();
        var pending = view is null or "pending" ? await store.AwaitingVerificationAsync(actor.CompanyId, visible, from, to, offset + 50, ct) : [];
        var recorded = view == "pending" ? [] : await store.LatestVerificationsAsync(actor.CompanyId, visible, from, to, offset + 50, ct,
            view == "review" ? OvertimeVerificationOutcome.RequiresReview : null, view switch
            {
                "payroll" => OvertimeCompensationStatus.Pending, "reconciliation" => OvertimeCompensationStatus.RequiresReconciliation, _ => null
            });
        return pending.Select(Row).Concat(recorded.Select(Row)).OrderByDescending(x => x.WorkDate).ThenBy(x => x.Id)
            .Skip(offset).Take(50).ToArray();
    }

    public Task<OvertimeEmployeeChoice[]> OptionsAsync(CancellationToken ct) => directory.VisibleAsync(
        access.Require(OvertimePermissions.VerificationManage, false), OvertimePermissions.VerificationManage, ct);

    public async Task<OvertimeVerificationDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.VerificationRead, false);
        var (request, history, employee) = await LoadAsync(actor.CompanyId, id, ct);
        await RequireScopeAsync(actor, employee, OvertimePermissions.VerificationRead, ct);
        return new(history.Length > 0 ? Row(history[^1]) : Row(request!),
            request?.Plan() is OvertimePlan plan ? plan with { PolicyRules = null } : null, request?.Authorization(),
            history.Select(View).ToArray());
    }

    public async Task<OvertimePunch[]> PunchesAsync(Guid employee, DateOnly date, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.VerificationRead, false);
        await RequireScopeAsync(actor, employee, OvertimePermissions.VerificationRead, ct);
        ValidateDate(date);
        return await attendance.ReadAsync(employee, date.AddDays(-1), date.AddDays(1), ct);
    }

    public async Task<OvertimeEvidenceChoice[]> DocumentsAsync(Guid employee, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.VerificationManage, false);
        await RequireScopeAsync(actor, employee, OvertimePermissions.VerificationManage, ct);
        return await directory.EvidenceAsync(actor, employee, ct);
    }

    public Task<OvertimeVerificationView> RecordAsync(Guid id, OvertimeVerificationInput input, CancellationToken ct)
    {
        ValidateDate(input.WorkDate);
        if (id == Guid.Empty || input.OperationId == Guid.Empty) throw new ArgumentException("Record and operation IDs are required.");
        var permission = input.ResolveReview ? OvertimePermissions.VerificationReview : OvertimePermissions.VerificationManage;
        var actor = access.Require(permission, true);
        return store.WriteWithScheduleAsync(actor.CompanyId, async () =>
        {
            var request = await store.RequestAsync(actor.CompanyId, id, true, ct);
            var history = await store.VerificationHistoryAsync(actor.CompanyId, id, ct);
            var last = history.LastOrDefault();
            var employee = request?.EmployeeId ?? last?.EmployeeId ?? input.EmployeeId;
            var workDate = request?.WorkDate ?? last?.WorkDate ?? input.WorkDate;
            await RequireScopeAsync(actor, employee, permission, ct);
            if (employee != input.EmployeeId || workDate != input.WorkDate)
                throw new InvalidOperationException("Verification must preserve the employment and target work date.");
            var fingerprint = Fingerprint(input);
            var replay = Replay(history, actor, input.OperationId, fingerprint);
            if (replay is not null) return View(replay);
            if ((last?.Version ?? 0) != input.Version) throw new InvalidOperationException("Verification changed. Reload it before saving.");
            if (request?.State == OvertimeRequestState.Cancelled) throw new InvalidOperationException("This overtime request was cancelled.");
            if (last is not null && last.Outcome != OvertimeVerificationOutcome.RequiresReview)
                throw new InvalidOperationException("Reopen the previous verification before making a correction.");
            if (input.ResolveReview && (last?.Outcome != OvertimeVerificationOutcome.RequiresReview || last.ActorUserId == actor.UserId ||
                actor.EmployeeId is null || actor.EmployeeId == employee))
                throw new UnauthorizedAccessException("An independent reviewer must resolve the recorded verification.");

            var remarks = Remarks(input.Remarks);
            var snapshot = await EvaluateAsync(actor, employee, id, input, request, ct);
            var review = snapshot.ReviewIssues.Length > 0 || input.SendToReview;
            var outcome = review ? OvertimeVerificationOutcome.RequiresReview : input.NotPerformed ? OvertimeVerificationOutcome.NotPerformed :
                snapshot.ActualMinutes < snapshot.Authorization?.Minutes ? OvertimeVerificationOutcome.PartiallyVerified : OvertimeVerificationOutcome.Verified;
            var minutes = outcome is OvertimeVerificationOutcome.Verified or OvertimeVerificationOutcome.PartiallyVerified ? snapshot.ActualMinutes : 0;
            return Append(actor, id, employee, workDate, request?.Id, input.Version + 1, input.OperationId, fingerprint, snapshot, outcome, remarks, minutes);
        }, ct);
    }

    public Task<OvertimeVerificationView> ReopenAsync(Guid id, OvertimeReopenInput input, CancellationToken ct)
    {
        if (input.OperationId == Guid.Empty) throw new ArgumentException("An operation ID is required.");
        var actor = access.Require(OvertimePermissions.VerificationReview, true);
        return store.WriteWithScheduleAsync(actor.CompanyId, async () =>
        {
            var (_, history, employee) = await LoadAsync(actor.CompanyId, id, ct);
            await RequireScopeAsync(actor, employee, OvertimePermissions.VerificationReview, ct);
            var fingerprint = Fingerprint(input);
            var replay = Replay(history, actor, input.OperationId, fingerprint);
            if (replay is not null) return View(replay);
            var last = history.LastOrDefault() ?? throw new InvalidOperationException("There is no verification to reopen.");
            if (last.Version != input.Version || last.Outcome == OvertimeVerificationOutcome.RequiresReview)
                throw new InvalidOperationException("This verification is already open or has changed.");
            if (OvertimeCompensationService.Blocking(await store.CompensationHistoryAsync(actor.CompanyId, id, ct)))
                throw new InvalidOperationException("Review or reverse the existing compensation disposition before reopening verification.");
            var snapshot = last.Snapshot() with { ReviewIssues = ["Verification reopened for correction."] };
            return Append(actor, id, employee, last.WorkDate, last.RequestId, input.Version + 1, input.OperationId, fingerprint, snapshot,
                OvertimeVerificationOutcome.RequiresReview, Remarks(input.Remarks), 0);
        }, ct);
    }

    private async Task<OvertimeVerificationSnapshot> EvaluateAsync(OvertimeActor actor, Guid employee, Guid record,
        OvertimeVerificationInput input, OvertimeRequest? request, CancellationToken ct)
    {
        var company = actor.CompanyId;
        var plan = request?.Plan();
        var authorization = request?.State == OvertimeRequestState.Approved ? request.Authorization() : null;
        var currentPolicy = plan?.PolicyId is null ? await store.PolicyAtAsync(company, input.WorkDate, ct) : null;
        var rules = plan?.PolicyRules ?? currentPolicy?.Rules();
        var employment = await directory.EmploymentAsync(company, employee, input.WorkDate, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(plan?.TimeZone ?? await directory.TimeZoneAsync(company, ct));
        var documents = input.Documents ?? [];
        var punches = input.Punches ?? [];
        await evidence.RequireAuthorizedEvidenceAsync(actor, employee, documents, ct);
        if (punches.Length > 10 || punches.Distinct().Count() != punches.Length)
            throw new ArgumentException("Select up to 10 distinct raw attendance references.");
        if (punches.Length > 0)
        {
            var available = await attendance.ReadAsync(employee, input.WorkDate.AddDays(-1), input.WorkDate.AddDays(1), ct);
            if (punches.Except(available.Select(x => x.Reference)).Any()) throw new ArgumentException("Raw attendance evidence is unavailable.");
        }
        var issues = new List<string>();
        if (actor.EmployeeId is not Guid verifier || verifier == employee || employment.PersonId != Guid.Empty &&
            (await directory.EmploymentAsync(company, verifier, input.WorkDate, ct)).PersonId == employment.PersonId)
            issues.Add("An independent verifier is required.");
        if (input.NotPerformed)
        {
            if (authorization is null || input.Start.HasValue || input.End.HasValue || input.UnpaidBreakMinutes != 0)
                throw new ArgumentException("Not performed requires an approved request and no actual interval or break.");
            if (authorization.Window.End > clock.GetUtcNow()) throw new ArgumentException("The approved overtime interval has not ended.");
            return new(employment, zone.Id, plan?.PolicyId, rules, null, 0, 0, authorization, [], documents, punches, issues.ToArray());
        }
        if (input.Start is not DateTime start || input.End is not DateTime end) throw new ArgumentException("Actual start and end times are required.");
        var actual = new OvertimeWindow(OvertimeDuration.InZone(start, zone), OvertimeDuration.InZone(end, zone));
        if (actual.End > clock.GetUtcNow()) throw new ArgumentException("Actual overtime cannot end in the future.");
        var first = DateOnly.FromDateTime(start);
        var last = DateOnly.FromDateTime(end.AddTicks(-1));
        if (first < input.WorkDate || first > input.WorkDate.AddDays(1) || last > input.WorkDate.AddDays(1) || actual.End <= actual.Start)
            throw new ArgumentException("The actual interval must fall on the work date or the following local date and have a positive duration.");
        var schedule = await directory.ScheduleAsync(company, employee, input.WorkDate.AddDays(-1), last, ct);
        var segments = OvertimeDuration.Split(actual, input.UnpaidBreakMinutes, zone, null, schedule.ToDictionary(x => x.Date));
        var minutes = segments.Sum(x => x.Minutes);
        if (rules is null) issues.Add("No applicable published policy is available.");
        if (rules?.RequiresVerificationEvidence == true && documents.Length == 0 && punches.Length == 0)
            issues.Add("The policy requires verified supporting evidence.");
        if (!input.ResolveReview && (authorization is null || actual.Start < authorization.Window.Start || actual.End > authorization.Window.End ||
            minutes > authorization.Minutes))
            issues.Add("Actual overtime is outside the approved authorization and requires independent review.");
        if (schedule.Any(x => x.StartsAt is DateTimeOffset regularStart && x.EndsAt is DateTimeOffset regularEnd &&
            actual.Overlaps(new(regularStart, regularEnd)))) issues.Add("Actual hours overlap a published regular shift.");
        if (!input.ResolveReview && (!schedule.Any(x => x.Date == input.WorkDate && x.Published) ||
            segments.Any(segment => !schedule.Any(day => day.Date == segment.Date && day.Published))))
            issues.Add("Actual hours require review because the schedule is incomplete.");
        if (await directory.LeaveConflictAsync(company, employee, input.WorkDate, actual, zone, ct))
            issues.Add("Actual hours overlap pending or approved leave.");
        if (await directory.AttendanceConflictAsync(company, employee, input.WorkDate, actual, ct))
            issues.Add("Actual hours overlap a submitted or approved attendance work application.");
        if (await store.HasVerifiedOverlapAsync(company, employee, record, actual, ct))
            issues.Add("Actual hours overlap an already verified overtime interval.");
        return new(employment, zone.Id, plan?.PolicyId ?? currentPolicy?.Id, rules, actual, input.UnpaidBreakMinutes,
            minutes, authorization, segments, documents, punches, issues.ToArray());
    }

    private OvertimeVerificationView Append(OvertimeActor actor, Guid id, Guid employee, DateOnly date, Guid? request, int version,
        Guid operation, string fingerprint, OvertimeVerificationSnapshot snapshot, OvertimeVerificationOutcome outcome, string remarks, int minutes)
    {
        var row = new OvertimeVerificationRevision
        {
            CompanyId = actor.CompanyId, RecordId = id, EmployeeId = employee, RequestId = request, WorkDate = date,
            Version = version, OperationId = operation, OperationFingerprint = fingerprint, Outcome = outcome, Remarks = remarks,
            ActorUserId = actor.UserId, RecordedAt = clock.GetUtcNow(), StartsAt = snapshot.Actual?.Start, EndsAt = snapshot.Actual?.End,
            VerifiedMinutes = minutes, SnapshotJson = JsonSerializer.Serialize(snapshot)
        };
        store.Add(row);
        return View(row);
    }

    private async Task<(OvertimeRequest? Request, OvertimeVerificationRevision[] History, Guid Employee)> LoadAsync(Guid company, Guid id, CancellationToken ct)
    {
        var request = await store.RequestAsync(company, id, false, ct);
        var history = await store.VerificationHistoryAsync(company, id, ct);
        var employee = request?.EmployeeId ?? history.LastOrDefault()?.EmployeeId ?? throw new KeyNotFoundException("Overtime record not found.");
        if (history.Length == 0 && request?.State != OvertimeRequestState.Approved) throw new KeyNotFoundException("Overtime record not found.");
        return (request, history, employee);
    }

    private async Task RequireScopeAsync(OvertimeActor actor, Guid employee, string permission, CancellationToken ct)
    {
        if (!(await directory.VisibleAsync(actor, permission, ct)).Any(x => x.Id == employee))
            throw new KeyNotFoundException("Employment not found.");
    }

    private static OvertimeVerificationRevision? Replay(OvertimeVerificationRevision[] history, OvertimeActor actor, Guid operation, string fingerprint)
    {
        var entry = history.SingleOrDefault(x => x.OperationId == operation);
        if (entry is not null && (entry.ActorUserId != actor.UserId || entry.OperationFingerprint != fingerprint))
            throw new InvalidOperationException("This operation ID was used for a different verification.");
        return entry;
    }

    private static OvertimeVerificationRow Row(OvertimeRequest row) => new(row.Id, row.EmployeeId, row.Plan().Employment.Name,
        row.WorkDate, row.Id, row.Authorization()?.Minutes ?? 0, 0, null);

    private static OvertimeVerificationRow Row(OvertimeVerificationRevision row) => new(row.RecordId, row.EmployeeId,
        row.Snapshot().Employment.Name, row.WorkDate, row.RequestId, row.Snapshot().Authorization?.Minutes ?? 0, row.VerifiedMinutes, row.Outcome);

    private static OvertimeVerificationView View(OvertimeVerificationRevision row)
    {
        var snapshot = row.Snapshot();
        return new(Row(row), row.Version, snapshot with { PolicyRules = null }, row.Remarks, row.RecordedAt,
            snapshot.PolicyRules?.AllowPaidOvertime == true, snapshot.PolicyRules?.Cto is not null);
    }

    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static string Remarks(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 1000 ? value.Trim() :
        throw new ArgumentException("Enter verification remarks with up to 1000 characters.");
    private static void ValidateDate(DateOnly value)
    {
        if (value.Year is < 1900 or > 9998) throw new ArgumentException("Enter a valid work date.");
    }
}
