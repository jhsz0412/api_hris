using Timekeeping.Domain;

namespace Timekeeping.Application;

public sealed record RemoteWorkInput(WorkPortion Portion, string Category, string Location, string Activities,
    string? Contact, TimeOnly? FromTime, TimeOnly? ToTime, int StartDayOffset, int EndDayOffset,
    TimeOnly? BreakStart, TimeOnly? BreakEnd, int BreakStartDayOffset, int BreakEndDayOffset);

public sealed class RemoteWorkRules(AttendanceWorkContextService context, IAttendanceCategoryCatalog categories,
    IAttendanceWorkConflicts conflicts) : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.RemoteWork;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        var input = AttendanceRuleInput.Read<RemoteWorkInput>(application);
        var category = AttendanceWorkAuthorization.Category(categories, application, input.Category);
        var location = AttendanceWorkAuthorization.Text(input.Location, "Work location", 200);
        var activities = AttendanceWorkAuthorization.Text(input.Activities, "Expected tasks or deliverables", 1000);
        var contact = AttendanceWorkAuthorization.Optional(input.Contact, "Contact availability", 150);
        if (input.FromTime is not { } from || input.ToTime is not { } to)
            throw new ArgumentException("Enter planned start and end times.");
        if ((input.BreakStart is null) != (input.BreakEnd is null))
            throw new ArgumentException("Enter both planned break times.");
        var schedules = await context.SchedulesAsync(application.CompanyId, application.EmployeeId, application.From, application.To, ct);
        var days = new List<AuthorizedWorkDay>();
        foreach (var day in schedules.Where(day => day.Status == ExpectedWorkStatus.Working))
        {
            var span = AttendanceWorkAuthorization.LocalSpan(day, from, to, input.StartDayOffset, input.EndDayOffset);
            var plannedBreak = input.BreakStart is { } start && input.BreakEnd is { } end
                ? AttendanceWorkAuthorization.LocalSpan(day, start, end, input.BreakStartDayOffset, input.BreakEndDayOffset)
                : null;
            if (plannedBreak is not null && (plannedBreak.Start < span.Start || plannedBreak.End > span.End))
                throw new ArgumentException("The planned break must be inside the planned shift.");
            var intervals = Resolve(day, input.Portion, span, plannedBreak);
            var minutes = AttendanceWorkAuthorization.Minutes(intervals);
            var required = input.Portion switch
            {
                WorkPortion.Full => day.ExpectedMinutes,
                WorkPortion.FirstHalf or WorkPortion.SecondHalf => day.ExpectedMinutes / 2,
                WorkPortion.Hourly => 1,
                _ => throw new ArgumentException("Select a valid remote work portion.")
            };
            if (minutes < required || minutes > day.ExpectedMinutes)
                throw new ArgumentException($"Planned hours must cover the selected portion of the published shift on {day.WorkDate:yyyy-MM-dd}.");
            await AttendanceWorkAuthorization.CheckConflictsAsync(conflicts, application, day.WorkDate, intervals, ct);
            days.Add(new(day, intervals, minutes, span, plannedBreak));
        }
        if (days.Count == 0)
            throw new ArgumentException("Select at least one published working day for Remote Work.");
        return new AuthorizedWorkSnapshot(category, location, application.Reason, activities, [.. days], Contact: contact);
    }

    private static ExpectedWorkInterval[] Resolve(ExpectedWorkDay day, WorkPortion portion,
        ExpectedWorkInterval span, ExpectedWorkInterval? plannedBreak)
    {
        var available = day.WorkingIntervals;
        if (day.FlexibleWindow is { } flexible)
        {
            if (span.Start < flexible.EarliestTimeIn || span.End > flexible.LatestTimeOut ||
                (portion == WorkPortion.Full && (span.Start > flexible.LatestTimeIn ||
                    span.Start > flexible.CoreStart || span.End < flexible.CoreEnd)))
                throw new ArgumentException("Planned times must fit the flexible shift bounds and applicable core hours.");
            if (portion == WorkPortion.Full && flexible.CoreStart is { } coreStart && flexible.CoreEnd is { } coreEnd &&
                plannedBreak is not null && plannedBreak.Start < coreEnd && coreStart < plannedBreak.End)
                throw new ArgumentException("The planned break overlaps mandatory core hours.");
            var unpaidBreaks = day.Breaks.Where(item => !item.IsPaid).ToArray();
            if (flexible.BreakRule == "Flexible" && portion == WorkPortion.Full &&
                (plannedBreak is null ? 0 : AttendanceWorkAuthorization.Minutes([plannedBreak])) <
                    unpaidBreaks.Sum(item => (item.End - item.Start).TotalMinutes))
                throw new ArgumentException("Include the required unpaid break in the planned shift.");
            available = [new(flexible.EarliestTimeIn, flexible.LatestTimeOut)];
            if (flexible.BreakRule == "Fixed")
                foreach (var item in unpaidBreaks)
                    available = Exclude(available, new(item.Start, item.End));
        }
        else if (span.Start < day.StartsAt || span.End > day.EndsAt)
            throw new ArgumentException("Planned times must stay within the published working shift.");
        if (portion is WorkPortion.FirstHalf or WorkPortion.SecondHalf)
            available = AttendanceWorkAuthorization.Intervals(day, portion, null, null, 0, 0);
        var intervals = AttendanceWorkAuthorization.Intersect(available, span);
        return plannedBreak is null ? intervals : Exclude(intervals, plannedBreak);
    }

    private static ExpectedWorkInterval[] Exclude(ExpectedWorkInterval[] intervals, ExpectedWorkInterval gap) =>
        intervals.SelectMany(item => new ExpectedWorkInterval[]
        {
            new(item.Start, item.End < gap.Start ? item.End : gap.Start),
            new(item.Start > gap.End ? item.Start : gap.End, item.End)
        }).Where(item => item.Start < item.End).ToArray();
}
