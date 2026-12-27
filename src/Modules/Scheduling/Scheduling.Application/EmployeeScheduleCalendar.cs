using System.Text.Json;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class EmployeeScheduleCalendar(ISchedulingStore store, ICompanyContext companies) : IEmployeeScheduleCalendar
{
    public async Task<ScheduleDayView[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (companies.CompanyId != companyId || !companies.CanReadCompany(companyId))
            throw new UnauthorizedAccessException();
        PatternService.ValidateRange(from, to, 93);
        var days = (await store.PublishedAsync(companyId, [employeeId], from, to, ct)).ToDictionary(day => day.WorkDate);
        return ScheduleDates.Range(from, to).Select(date => days.TryGetValue(date, out var day)
            ? Describe(day, true) : Missing(employeeId, date)).ToArray();
    }

    internal static ScheduleDayView Describe(EmployeeScheduleDay day, bool published) =>
        new(day.EmployeeId, day.WorkDate, day.Status, published, published ? day.Id : null, published ? day.Revision : null,
            day.PatternVersionId, day.ShiftRevisionId, day.ShiftName, day.TimeZoneId, day.StartsAt, day.EndsAt, day.ExpectedMinutes,
            JsonSerializer.Deserialize<ResolvedBreak[]>(day.BreaksJson) ?? []);

    internal static ScheduleDayView Missing(Guid employee, DateOnly date) => new(employee, date, ScheduleDayStatus.Missing,
        false, null, null, null, null, null, null, null, null, 0, []);
}

internal static class ScheduleDates
{
    internal static IEnumerable<DateOnly> Range(DateOnly from, DateOnly to) =>
        Enumerable.Range(from.DayNumber, to.DayNumber - from.DayNumber + 1).Select(DateOnly.FromDayNumber);
}
