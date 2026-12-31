using System.Text.Json;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class ScheduleChangePlanner(ISchedulingStore store, ILeaveOrganizationDirectory organization,
    IScheduleChangeLeaveCheck leave, IScheduleOvertimeCheck overtime, TimeProvider clock)
{
    internal async Task<(DateOnly Today, TimeZoneInfo Zone)> BusinessClockAsync(Guid company, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(company, ct));
        return (DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime), zone);
    }

    internal async Task<(EmployeeScheduleDay Original, EmployeeScheduleDay Proposed)> PlanAsync(Guid company,
        Guid employee, DateOnly date, Guid expectedRevision, Guid? replacement, bool holidayWork, bool requireActiveShift, CancellationToken ct,
        IReadOnlySet<DateOnly>? batchDates = null)
    {
        var (today, zone) = await BusinessClockAsync(company, ct);
        if (date <= today) throw new ScheduleChangeConflictException("Schedule changes require a future work date.");
        var employment = (await organization.EmploymentsAsync(company, date, [employee], ct)).SingleOrDefault();
        var currentEmployment = (await organization.EmploymentsAsync(company, today, [employee], ct)).SingleOrDefault();
        if (employment is not { IsEligible: true } || currentEmployment is not { IsEligible: true })
            throw new ScheduleChangeConflictException("The company employment is no longer eligible for this work date.");
        var adjacent = await store.PublishedAsync(company, [employee], date.AddDays(-1),
            DateOnly.FromDayNumber(Math.Min(date.DayNumber + 1, DateOnly.MaxValue.DayNumber)), ct);
        var original = adjacent.SingleOrDefault(row => row.WorkDate == date);
        if (original is null) throw new ScheduleChangeConflictException("Publish a schedule for this date first.");
        if (expectedRevision != Guid.Empty && original.Id != expectedRevision)
            throw new ScheduleChangeConflictException("The original schedule has changed.");
        if (await leave.HasLeaveAsync(company, employee, date, ct))
            throw new ScheduleChangeConflictException("Pending or approved leave covers this work date.");
        ShiftDefinition? definition = null;
        ResolvedShift? shift = null;
        if (replacement is Guid shiftId)
        {
            definition = (await store.ShiftRevisionsAsync(company, [shiftId], ct)).SingleOrDefault()
                ?? throw new ScheduleChangeConflictException("The replacement shift does not belong to this company.");
            if (requireActiveShift && (!definition.IsActive || !definition.IsCurrent))
                throw new ScheduleChangeConflictException("Choose a current active replacement shift.");
            if (!holidayWork && (await store.HolidaysAsync(company, date, date, ct)).Length > 0)
                throw new ScheduleChangeConflictException("Work on a company holiday requires an authorized HR override.");
            try { shift = definition.Resolve(date, zone); }
            catch (ArgumentException error) { throw new ScheduleChangeConflictException(error.Message); }
            if (adjacent.Any(row => row.WorkDate != date && batchDates?.Contains(row.WorkDate) != true &&
                row.StartsAt < shift.Interval.End && shift.Interval.Start < row.EndsAt))
                throw new ScheduleChangeConflictException("The replacement overlaps an adjacent published shift.");
        }
        return (original, new EmployeeScheduleDay
        {
            CompanyId = company, EmployeeId = employee, WorkDate = date, PatternVersionId = original.PatternVersionId,
            Revision = original.Revision + 1, TimeZoneId = zone.Id, HolidayWorkAuthorized = holidayWork && shift is not null,
            ShiftRevisionId = definition?.Id, ShiftName = definition?.Name, StartsAt = shift?.Interval.Start, EndsAt = shift?.Interval.End,
            ExpectedMinutes = shift?.ExpectedMinutes ?? 0, BreaksJson = JsonSerializer.Serialize(shift?.Breaks ?? [])
        });
    }

    internal async Task<(EmployeeScheduleDay Original, EmployeeScheduleDay Proposed)[]> PlanBatchAsync(Guid company,
        Guid employee, ScheduleChangeLine[] lines, bool holidayWork, bool requireActiveShift, CancellationToken ct)
    {
        var dates = lines.Select(line => line.WorkDate).ToHashSet();
        if (lines.Length is < 1 or > 31 || dates.Count != lines.Length || dates.Max().DayNumber - dates.Min().DayNumber >= 31)
            throw new ArgumentException("Select unique work dates within a range of 1 to 31 days.");
        var result = new List<(EmployeeScheduleDay Original, EmployeeScheduleDay Proposed)>();
        foreach (var line in lines.OrderBy(line => line.WorkDate))
            result.Add(await PlanAsync(company, employee, line.WorkDate, line.OriginalRevisionId, line.ShiftRevisionId,
                holidayWork, requireActiveShift, ct, dates));
        var shifts = result.Select(plan => plan.Proposed).Where(row => row.StartsAt.HasValue).OrderBy(row => row.StartsAt).ToArray();
        for (var index = 1; index < shifts.Length; index++)
            if (shifts[index].StartsAt < shifts[index - 1].EndsAt)
                throw new ScheduleChangeConflictException("Proposed shifts overlap across work dates in this application.");
        return [.. result];
    }

    internal async Task<ScheduleOvertimeConflict[]> OvertimeAsync(Guid company, Guid employee,
        (EmployeeScheduleDay Original, EmployeeScheduleDay Proposed)[] plan, CancellationToken ct)
    {
        var from = plan[0].Original.WorkDate;
        var to = plan[^1].Original.WorkDate;
        var requests = await overtime.OpenAsync(company, [employee], from.AddDays(-1),
            DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, to.DayNumber + 1)), ct);
        return requests.Where(request => plan.Any(day => request.WorkDate == day.Original.WorkDate ||
            day.Proposed.StartsAt < request.EndsAt && request.StartsAt < day.Proposed.EndsAt)).ToArray();
    }

    internal async Task<Guid> ApplyAsync(ScheduleChangeApplication application, CancellationToken ct,
        bool acknowledgeReconciliation = false)
    {
        var plan = await PlanBatchAsync(application.CompanyId, application.EmployeeId, application.Lines(),
            application.HolidayWorkAuthorized, requireActiveShift: false, ct);
        if (!acknowledgeReconciliation && (await OvertimeAsync(application.CompanyId, application.EmployeeId, plan, ct)).Length > 0)
            throw new ScheduleChangeConflictException("Existing overtime requires authorized reconciliation before applying this change.");
        var current = new List<EmployeeScheduleDay>(plan.Length);
        foreach (var day in plan)
            current.Add(await store.PublishedForUpdateAsync(application.CompanyId, application.EmployeeId, day.Original.WorkDate, ct)
                ?? throw new ScheduleChangeConflictException("An original schedule is unavailable."));
        foreach (var day in current) day.Retire();
        foreach (var day in plan) store.Add(day.Proposed);
        var revisions = plan.Select(day => day.Proposed.Id).ToArray();
        application.RecordAppliedRevisions(revisions);
        return revisions[0];
    }
}
