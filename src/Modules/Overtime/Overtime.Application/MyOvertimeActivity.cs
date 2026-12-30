using Overtime.Domain;

namespace Overtime.Application;

public sealed record MyOvertimeContext(DateOnly WorkDate, string TimeZone, string? PolicyName, bool AllowsCto,
    OvertimeScheduleDay[] Schedule);
public sealed record MyOvertimeCredit(OvertimeCompensationKind Kind, OvertimeCompensationStatus Status, decimal? LeaveDays, DateOnly? ExpiresOn);
public sealed record MyOvertimeActivityRow(Guid VerificationId, Guid? RequestId, DateOnly WorkDate, int ApprovedMinutes,
    int ActualMinutes, int VerifiedMinutes, OvertimeVerificationOutcome Outcome, MyOvertimeCredit[] Compensation);

public partial interface IOvertimeStore
{
    Task<OvertimeCompensationRevision[]> CompensationForVerificationsAsync(Guid company, Guid[] verifications, CancellationToken ct);
}

public sealed class MyOvertimeActivity(IOvertimeAccess access, IOvertimeStore store, IOvertimeRequestDirectory directory)
{
    public async Task<MyOvertimeContext> ContextAsync(DateOnly workDate, CancellationToken ct)
    {
        if (workDate.Year is < 1900 or > 9998) throw new ArgumentException("Enter a valid work date.");
        var actor = access.Require(OvertimePermissions.SelfOwn, false);
        var employee = actor.EmployeeId ?? throw new UnauthorizedAccessException();
        var policy = await store.PolicyAtAsync(actor.CompanyId, workDate, ct);
        var timeZone = await directory.TimeZoneAsync(actor.CompanyId, ct);
        var schedule = await directory.ScheduleAsync(actor.CompanyId, employee, workDate.AddDays(-1), workDate.AddDays(1), ct);
        return new(workDate, timeZone, policy?.Name, policy?.Rules().Cto is not null, schedule);
    }

    public async Task<MyOvertimeActivityRow[]> ListAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (from > to) throw new ArgumentException("Select a valid date range.");
        var actor = access.Require(OvertimePermissions.SelfOwn, false);
        var rows = await store.LatestVerificationsAsync(actor.CompanyId, [actor.EmployeeId ?? throw new UnauthorizedAccessException()], from, to, 50, ct);
        var compensation = await store.CompensationForVerificationsAsync(actor.CompanyId, rows.Select(x => x.RecordId).ToArray(), ct);
        return rows.Select(row => Project(row, compensation.Where(x => x.VerificationId == row.RecordId))).ToArray();
    }

    internal async Task<MyOvertimeActivityRow?> RequestProgressAsync(Guid company, Guid id, CancellationToken ct)
    {
        var latest = (await store.VerificationHistoryAsync(company, id, ct)).LastOrDefault();
        return latest is null ? null : Project(latest, await store.CompensationHistoryAsync(company, id, ct));
    }

    internal static MyOvertimeActivityRow Project(OvertimeVerificationRevision row, IEnumerable<OvertimeCompensationRevision> history)
    {
        var snapshot = row.Snapshot();
        return new(row.RecordId, row.RequestId, row.WorkDate, snapshot.Authorization?.Minutes ?? 0, snapshot.ActualMinutes,
            row.VerifiedMinutes, row.Outcome, history.GroupBy(x => x.Id).Select(x => x.MaxBy(item => item.Version)!)
                .Select(entry => new MyOvertimeCredit(entry.Kind, entry.Status, entry.Snapshot().CtoDays, entry.ExpiresOn)).ToArray());
    }
}
