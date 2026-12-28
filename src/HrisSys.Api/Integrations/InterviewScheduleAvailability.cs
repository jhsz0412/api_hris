using Recruitment.Application;
using Scheduling.Application;
using Scheduling.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class InterviewScheduleAvailability(IEmployeeScheduleCalendar calendar) : IInterviewAvailability
{
    public async Task<string[]> ConflictsAsync(Guid company, Guid[] interviewers, DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc, string timeZoneId, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var firstDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startsAtUtc, zone).DateTime);
        var lastDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(endsAtUtc, zone).DateTime);
        foreach (var employee in interviewers)
        {
            var days = await calendar.ReadPublishedAsync(company, employee, firstDate, lastDate, ct);
            foreach (var day in days)
            {
                var midnight = day.WorkDate.ToDateTime(TimeOnly.MinValue);
                var dayStart = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, zone), TimeSpan.Zero);
                var nextMidnight = day.WorkDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var dayEnd = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(nextMidnight, zone), TimeSpan.Zero);
                var segmentStart = startsAtUtc > dayStart ? startsAtUtc : dayStart;
                var segmentEnd = endsAtUtc < dayEnd ? endsAtUtc : dayEnd;
                if (segmentEnd <= segmentStart || day.Status == ScheduleDayStatus.Missing) continue;
                if (day.Status != ScheduleDayStatus.Working || day.WorkingIntervals is not { Count: > 0 } intervals ||
                    !intervals.Any(interval => interval.Start <= segmentStart && interval.End >= segmentEnd))
                    return ["An interviewer has a published schedule conflict during the selected time."];
            }
        }
        return [];
    }
}
