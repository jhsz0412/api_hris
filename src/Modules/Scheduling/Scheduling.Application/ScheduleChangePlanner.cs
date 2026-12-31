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
        Guid employee, DateOnly date, Guid expectedRevision, Guid? replacement, bool holidayWork, bool requireActiveShift, CancellationToken ct)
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
            if (adjacent.Any(row => row.WorkDate != date && row.StartsAt < shift.Interval.End && shift.Interval.Start < row.EndsAt))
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

    internal async Task<Guid> ApplyAsync(ScheduleChangeApplication application, CancellationToken ct,
        bool acknowledgeReconciliation = false)
    {
        var plan = await PlanAsync(application.CompanyId, application.EmployeeId, application.WorkDate, application.OriginalRevisionId,
            application.ProposedShiftRevisionId, application.HolidayWorkAuthorized, requireActiveShift: false, ct);
        if (!acknowledgeReconciliation && (await overtime.OpenAsync(application.CompanyId, [application.EmployeeId],
                application.WorkDate, application.WorkDate, ct)).Length > 0)
            throw new ScheduleChangeConflictException("Existing overtime requires authorized reconciliation before applying this change.");
        var current = await store.PublishedForUpdateAsync(application.CompanyId, application.EmployeeId, application.WorkDate, ct)
            ?? throw new ScheduleChangeConflictException("The original schedule is unavailable.");
        current.Retire();
        store.Add(plan.Proposed);
        return plan.Proposed.Id;
    }
}
