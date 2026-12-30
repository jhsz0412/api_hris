using Overtime.Domain;

namespace Overtime.Application;

public static partial class OvertimePermissions
{
    public const string OverviewRead = "overtime.overview.read";
    public const string HistoryRead = "overtime.history.read";
}

public sealed record OvertimeReportRecords(OvertimeRequest[] Requests, OvertimeVerificationRevision[] Verifications,
    OvertimeCompensationRevision[] Compensation);
public sealed record OvertimeReportBucket(string Key, string Label, long RequestedMinutes, long ApprovedMinutes, long VerifiedMinutes);
public sealed record OvertimeOverviewCounters(int PendingSubmission, int UnderApproval, int AwaitingVerification, int NeedsVerificationReview,
    int PendingPayroll, int CtoCredits, int CtoReconciliation, int PolicyExceptions, int OutstandingCompensation);
public sealed record OvertimeOverview(DateOnly From, DateOnly To, OvertimeOverviewCounters Counts, OvertimeReportBucket Total,
    OvertimeReportBucket[] Departments, OvertimeReportBucket[] Employments, OvertimeReportBucket[] Periods,
    OvertimeReportBucket[] Classifications, OvertimePolicyChoice[] DepartmentOptions, OvertimeEmployeeChoice[] EmployeeOptions);
public sealed record OvertimeEmployeeHistory(OvertimeOverviewCounters Open, OvertimeRequestRow[] Requests, MyOvertimeActivityRow[] ActualWork);

public partial interface IOvertimeStore
{
    Task<OvertimeReportRecords> ReportRecordsAsync(Guid company, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct);
}

public sealed class OvertimeReportingService(IOvertimeAccess access, IOvertimeRequestDirectory directory, IOvertimeStore store, TimeProvider clock)
{
    public async Task<OvertimeOverview> OverviewAsync(DateOnly? from, DateOnly? to, Guid? employee, Guid? department,
        OvertimeWorkClass? classification, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.OverviewRead, false);
        var company = actor.CompanyId;
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(await directory.TimeZoneAsync(company, ct));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);
        var end = to ?? today;
        var start = from ?? (to ?? today).AddDays(-29);
        if (start.Year is < 1900 or > 9998 || end < start || end.DayNumber - start.DayNumber > 365 ||
            classification.HasValue && !Enum.IsDefined(classification.Value))
            throw new ArgumentException("Choose a period of up to 366 days and a valid work classification.");

        var people = await directory.VisibleAsync(actor, OvertimePermissions.OverviewRead, ct);
        var records = await store.ReportRecordsAsync(company, people.Where(x => employee == null || x.Id == employee)
            .Select(x => x.Id).ToArray(), start.AddDays(-2), end, ct);
        var requests = records.Requests.Select(x => (Row: x, Plan: x.Plan())).ToArray();
        var actual = records.Verifications.Select(x => (Row: x, Snapshot: x.Snapshot())).ToArray();
        var deptIds = requests.Select(x => x.Plan.Employment.DepartmentId).Concat(actual.Select(x => x.Snapshot.Employment.DepartmentId)).Distinct().ToArray();
        var deptNames = await directory.DepartmentNamesAsync(company, deptIds, ct);
        var employeeNames = people.ToDictionary(x => x.Id, x => x.Name);
        bool Includes(OvertimeEmployment employment) => department is null || employment.DepartmentId == department;
        bool IncludesClass(OvertimeSegment[] segments) => classification is null || segments.Any(x => x.Classification == classification);
        var scopedRequests = requests.Where(x => Includes(x.Plan.Employment) && IncludesClass(x.Plan.Segments)).ToArray();
        var scopedActual = actual.Where(x => Includes(x.Snapshot.Employment) && IncludesClass(x.Snapshot.Segments)).ToArray();
        var facts = new List<MinutesFact>();
        foreach (var (row, plan) in scopedRequests)
        {
            if (row.State != OvertimeRequestState.Draft)
                facts.AddRange(plan.Segments.Select(x => new MinutesFact(plan.Employment, x, x.Minutes, 0, 0)));
            if (row.Authorization() is { } authorization && row.State == OvertimeRequestState.Approved)
            {
                var approved = OvertimeDuration.Split(authorization.Window, authorization.UnpaidBreakMinutes,
                    TimeZoneInfo.FindSystemTimeZoneById(plan.TimeZone), plan.PolicyRules, plan.Schedule.ToDictionary(x => x.Date));
                facts.AddRange(approved.Select(x => new MinutesFact(plan.Employment, x, 0, x.Minutes, 0)));
            }
        }
        foreach (var (row, snapshot) in scopedActual.Where(x => x.Row.VerifiedMinutes > 0))
            facts.AddRange(snapshot.Segments.Select(x => new MinutesFact(snapshot.Employment, x, 0, 0, x.Minutes)));

        var relevant = facts.Where(x => x.Segment.Date >= start && x.Segment.Date <= end &&
            (classification == null || x.Segment.Classification == classification)).ToArray();
        var inPeriodRequests = scopedRequests.Where(x => x.Row.WorkDate >= start).Select(x => x.Row).ToArray();
        var inPeriodActual = scopedActual.Where(x => x.Row.WorkDate >= start).Select(x => x.Row).ToArray();
        var actualIds = inPeriodActual.Select(x => x.RecordId).ToHashSet();
        var compensation = records.Compensation.Where(x => actualIds.Contains(x.VerificationId)).ToArray();
        return new(start, end, Counts(inPeriodRequests, inPeriodActual, compensation), Bucket("total", "Total", relevant),
            relevant.GroupBy(x => x.Employment.DepartmentId).Select(x => Bucket(x.Key.ToString(), deptNames.GetValueOrDefault(x.Key, "Historical department"), x)).OrderBy(x => x.Label).ToArray(),
            relevant.GroupBy(x => x.Employment.EmployeeId).Select(x => Bucket(x.Key.ToString(), employeeNames.GetValueOrDefault(x.Key, "Employee"), x)).OrderBy(x => x.Label).ToArray(),
            relevant.GroupBy(x => x.Segment.Date.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture))
                .OrderBy(x => x.Key).Select(x => Bucket(x.Key, x.Key, x)).ToArray(),
            relevant.GroupBy(x => x.Segment.Classification).OrderBy(x => x.Key).Select(x => Bucket(((int)x.Key).ToString(), ClassLabel(x.Key), x)).ToArray(),
            deptIds.Select(id => new OvertimePolicyChoice(id, deptNames.GetValueOrDefault(id, "Historical department"))).OrderBy(x => x.Name).ToArray(), people);
    }

    public async Task<OvertimeEmployeeHistory> EmployeeHistoryAsync(Guid employee, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.HistoryRead, false);
        if (!(await directory.VisibleAsync(actor, OvertimePermissions.HistoryRead, ct)).Any(x => x.Id == employee))
            throw new KeyNotFoundException("Employment not found.");
        var records = await store.ReportRecordsAsync(actor.CompanyId, [employee], null, null, ct);
        var compensation = records.Compensation.ToLookup(x => x.VerificationId);
        return new(Counts(records.Requests, records.Verifications, records.Compensation), records.Requests.OrderByDescending(x => x.WorkDate)
            .Take(50).Select(x =>
            {
                var plan = x.Plan();
                return new OvertimeRequestRow(x.Id, employee, plan.Employment.Name, plan.Employment.EmployeeNumber, x.WorkDate, x.State, plan.RequestedMinutes);
            }).ToArray(), records.Verifications.OrderByDescending(x => x.WorkDate).Take(50)
            .Select(x => MyOvertimeActivity.Project(x, compensation[x.RecordId])).ToArray());
    }

    private static OvertimeOverviewCounters Counts(OvertimeRequest[] requests, OvertimeVerificationRevision[] actual, OvertimeCompensationRevision[] compensation)
    {
        var linked = actual.Where(x => x.RequestId.HasValue).Select(x => x.RequestId!.Value).ToHashSet();
        return new(requests.Count(x => x.State == OvertimeRequestState.Submitted), requests.Count(x => x.State == OvertimeRequestState.UnderApproval),
            requests.Count(x => x.State == OvertimeRequestState.Approved && !linked.Contains(x.Id)),
            actual.Count(x => x.Outcome == OvertimeVerificationOutcome.RequiresReview),
            compensation.Count(x => x.Kind == OvertimeCompensationKind.Payroll && x.Status == OvertimeCompensationStatus.Pending),
            compensation.Count(x => x.Kind == OvertimeCompensationKind.Cto && x.Status == OvertimeCompensationStatus.Credited),
            compensation.Count(x => x.Status == OvertimeCompensationStatus.RequiresReconciliation), requests.Count(x => x.Exceptions().Length > 0),
            actual.Count(row => row.VerifiedMinutes > 0 && !compensation.Any(x => x.VerificationId == row.RecordId &&
                x.Status is OvertimeCompensationStatus.Settled or OvertimeCompensationStatus.Credited or
                    OvertimeCompensationStatus.Expired or OvertimeCompensationStatus.Reconciled)));
    }

    private sealed record MinutesFact(OvertimeEmployment Employment, OvertimeSegment Segment, int Requested, int Approved, int Verified);
    private static OvertimeReportBucket Bucket(string key, string label, IEnumerable<MinutesFact> information) => new(key, label,
        information.Sum(x => (long)x.Requested), information.Sum(x => (long)x.Approved), information.Sum(x => (long)x.Verified));

    private static string ClassLabel(OvertimeWorkClass value) => value switch
    {
        OvertimeWorkClass.WorkingDay => "Working day", OvertimeWorkClass.RestDay => "Rest day", OvertimeWorkClass.Holiday => "Holiday", _ => "Missing schedule"
    };
}
