using Timekeeping.Domain;

namespace Timekeeping.Application;

public enum WorkPortion { Full = 1, FirstHalf, SecondHalf, Hourly }
public sealed record OffsiteWorkInput(WorkPortion Portion, string Category, string Location, string Organization,
    string Purpose, string Activities, string? Contact, string? Phone, TimeOnly? FromTime, TimeOnly? ToTime,
    int StartDayOffset = 0, int EndDayOffset = 0);

public interface IAttendanceCategoryCatalog
{
    string[] List(Guid company, AttendanceApplicationType type);
}

public interface IAttendanceWindowSnapshot
{
    ExpectedWorkInterval[] Windows { get; }
}

public sealed record AuthorizedWorkDay(ExpectedWorkDay Schedule, ExpectedWorkInterval[] Intervals, int RequestedMinutes,
    ExpectedWorkInterval? PlannedSpan = null, ExpectedWorkInterval? PlannedBreak = null);
public sealed record AuthorizedWorkSnapshot(string Category, string Location, string Purpose, string Activities,
    AuthorizedWorkDay[] Days, string? Organization = null, string? Contact = null, string? Phone = null)
    : IAttendanceWindowSnapshot
{
    public int RequestedMinutes => Days.Sum(day => day.RequestedMinutes);
    public ExpectedWorkInterval[] Windows => Days.SelectMany(day => day.Intervals).ToArray();
}

public sealed class OfficialBusinessRules(AttendanceWorkContextService context, IAttendanceCategoryCatalog categories,
    IAttendanceWorkConflicts conflicts) : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.OfficialBusiness;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        var input = AttendanceRuleInput.Read<OffsiteWorkInput>(application);
        var category = AttendanceWorkAuthorization.Category(categories, application, input.Category);
        var location = AttendanceWorkAuthorization.Text(input.Location, "Destination", 200);
        var purpose = AttendanceWorkAuthorization.Text(input.Purpose, "Purpose", 500);
        var activities = AttendanceWorkAuthorization.Text(input.Activities, "Expected activities", 1000);
        var organization = AttendanceWorkAuthorization.Text(input.Organization, "Organization or client", 200);
        var contact = AttendanceWorkAuthorization.Optional(input.Contact, "Contact person", 150);
        var phone = AttendanceWorkAuthorization.Optional(input.Phone, "Contact number", 50);
        var schedule = await context.SchedulesAsync(application.CompanyId, application.EmployeeId, application.From, application.To, ct);
        var days = new List<AuthorizedWorkDay>();
        foreach (var day in schedule.Where(day => day.Status == ExpectedWorkStatus.Working))
        {
            var intervals = AttendanceWorkAuthorization.Intervals(day, input.Portion, input.FromTime, input.ToTime,
                input.StartDayOffset, input.EndDayOffset);
            await AttendanceWorkAuthorization.CheckConflictsAsync(conflicts, application, day.WorkDate, intervals, ct);
            var limit = input.Portion is WorkPortion.FirstHalf or WorkPortion.SecondHalf ? (day.ExpectedMinutes + 1) / 2 : day.ExpectedMinutes;
            days.Add(new(day, intervals, Math.Min(limit, AttendanceWorkAuthorization.Minutes(intervals))));
        }
        if (days.Count == 0 || days.Sum(day => day.RequestedMinutes) <= 0)
            throw new ArgumentException("Select at least one published working day for Official Business.");
        return new AuthorizedWorkSnapshot(category, location, purpose, activities, [.. days], organization, contact, phone);
    }
}

internal static class AttendanceWorkAuthorization
{
    internal static string Category(IAttendanceCategoryCatalog catalog, AttendanceApplication application, string? value)
    {
        var category = Text(value, "Work type", 100);
        return catalog.List(application.CompanyId, application.Type)
            .FirstOrDefault(item => string.Equals(item, category, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Select a configured work type.");
    }

    internal static string Text(string? value, string field, int maximum)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0 || text.Length > maximum)
            throw new ArgumentException($"Enter {field.ToLowerInvariant()} of up to {maximum} characters.");
        return text;
    }

    internal static string? Optional(string? value, string field, int maximum) =>
        string.IsNullOrWhiteSpace(value) ? null : Text(value, field, maximum);

    internal static ExpectedWorkInterval[] Intervals(ExpectedWorkDay day, WorkPortion portion, TimeOnly? from, TimeOnly? to,
        int startOffset, int endOffset)
    {
        if (day.WorkingIntervals.Length == 0) throw new InvalidOperationException("Working intervals are missing for this work date.");
        if (portion == WorkPortion.Full) return day.WorkingIntervals;
        if (portion is WorkPortion.FirstHalf or WorkPortion.SecondHalf)
        {
            var half = day.WorkingIntervals.Sum(item => (item.End - item.Start).Ticks) / 2;
            var output = new List<ExpectedWorkInterval>();
            foreach (var item in day.WorkingIntervals.OrderBy(item => item.Start))
            {
                var take = Math.Min(half, (item.End - item.Start).Ticks);
                half -= take;
                var middle = item.Start.AddTicks(take);
                if (portion == WorkPortion.FirstHalf && middle > item.Start) output.Add(new(item.Start, middle));
                if (portion == WorkPortion.SecondHalf && item.End > middle) output.Add(new(middle, item.End));
            }
            return [.. output];
        }
        if (portion != WorkPortion.Hourly || from is null || to is null) throw new ArgumentException("Select a portion and valid hourly times.");
        var span = LocalSpan(day, from.Value, to.Value, startOffset, endOffset);
        if (span.Start < day.WorkingIntervals.Min(item => item.Start) || span.End > day.WorkingIntervals.Max(item => item.End))
            throw new ArgumentException("Hourly work must stay within the published working shift.");
        var intervals = Intersect(day.WorkingIntervals, span);
        if (Minutes(intervals) <= 0) throw new ArgumentException("The requested times do not cover published working minutes.");
        return intervals;
    }

    internal static ExpectedWorkInterval LocalSpan(ExpectedWorkDay day, TimeOnly from, TimeOnly to, int startOffset, int endOffset)
    {
        if (startOffset is < 0 or > 1 || endOffset is < 0 or > 1 || day.WorkDate.DayNumber + Math.Max(startOffset, endOffset) > DateOnly.MaxValue.DayNumber)
            throw new ArgumentException("Use the work date or the following date for overnight work.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(day.TimeZoneId ?? throw new InvalidOperationException("The schedule has no company time zone."));
        var start = AttendanceWorkContextService.Local(day.WorkDate.AddDays(startOffset).ToDateTime(from), zone);
        var end = AttendanceWorkContextService.Local(day.WorkDate.AddDays(endOffset).ToDateTime(to), zone);
        if (end <= start || end - start > TimeSpan.FromHours(24)) throw new ArgumentException("Enter a work interval of up to 24 hours.");
        return new(start, end);
    }

    internal static ExpectedWorkInterval[] Intersect(IEnumerable<ExpectedWorkInterval> intervals, ExpectedWorkInterval span) =>
        intervals.Select(item => new ExpectedWorkInterval(item.Start > span.Start ? item.Start : span.Start,
            item.End < span.End ? item.End : span.End)).Where(item => item.Start < item.End).ToArray();

    internal static int Minutes(IEnumerable<ExpectedWorkInterval> intervals) =>
        (int)intervals.Sum(item => (item.End - item.Start).TotalMinutes);

    internal static async Task CheckConflictsAsync(IAttendanceWorkConflicts conflicts, AttendanceApplication application,
        DateOnly date, ExpectedWorkInterval[] intervals, CancellationToken ct)
    {
        foreach (var interval in intervals)
        {
            if (await conflicts.LeaveAsync(application.CompanyId, application.EmployeeId, date, interval, ct))
                throw new InvalidOperationException($"Requested work overlaps pending or approved leave on {date:yyyy-MM-dd}.");
            if (await conflicts.OvertimeAsync(application.CompanyId, application.EmployeeId, date, interval, ct))
                throw new InvalidOperationException($"Requested work overlaps existing overtime on {date:yyyy-MM-dd}.");
        }
    }
}
