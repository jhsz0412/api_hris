using System.Text.Json;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public enum DtrCorrectionType { MissingTimeIn = 1, MissingTimeOut, MissingBreak, IncorrectTimeIn, IncorrectTimeOut, IncorrectBreak, MissingAttendance }
public sealed record DtrCorrectionInput(DtrCorrectionType Type, string[]? OriginalIds, DateTime? TimeIn = null,
    DateTime? TimeOut = null, DateTime? BreakStart = null, DateTime? BreakEnd = null);
public sealed record DtrDetails(DtrCorrectionInput[] Corrections);
public sealed record DtrCorrection(DtrCorrectionType Type, AttendancePunch[] Original, DateTimeOffset? TimeIn,
    DateTimeOffset? TimeOut, DateTimeOffset? BreakStart, DateTimeOffset? BreakEnd);
public sealed record DtrSnapshot(ExpectedWorkDay Schedule, DtrCorrection[] Corrections);

public sealed class DtrApplicationRules(AttendanceWorkContextService context, TimeProvider clock) : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.Dtr;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        if (application.From != application.To) throw new ArgumentException("Choose one target work date for DTR corrections.");
        var work = await context.EvidenceAsync(application.CompanyId, application.EmployeeId, application.From, ct);
        if (work.Schedule.Status != ExpectedWorkStatus.Working)
            throw new ArgumentException("DTR corrections require a published working shift.");
        var input = AttendanceRuleInput.Read<DtrDetails>(application);
        if (input.Corrections is not { Length: >= 1 and <= 8 })
            throw new ArgumentException("Enter one to eight correction lines.");
        var lines = input.Corrections.Select(line => Validate(line, work)).ToArray();
        var originals = lines.SelectMany(line => line.Original).Select(punch => punch.Id).ToArray();
        if (originals.Distinct().Count() != originals.Length || lines.Count(line => line.TimeIn.HasValue) > 1 ||
            lines.Count(line => line.TimeOut.HasValue) > 1 ||
            lines.GroupBy(line => (line.BreakStart, line.BreakEnd)).Any(group => group.Key != (null, null) && group.Count() > 1))
            throw new ArgumentException("A punch or requested timestamp appears in multiple correction lines.");
        var starts = lines.Select(line => line.TimeIn).FirstOrDefault(time => time.HasValue);
        var ends = lines.Select(line => line.TimeOut).FirstOrDefault(time => time.HasValue);
        if (starts >= ends || lines.Any(line => line.BreakStart < starts || line.BreakEnd > ends))
            throw new ArgumentException("Check the order of time in, breaks and time out.");
        return new DtrSnapshot(work.Schedule, lines);
    }

    private DtrCorrection Validate(DtrCorrectionInput line, AttendanceWorkContext work)
    {
        var ids = line.OriginalIds ?? [];
        var original = work.Punches.Where(punch => ids.Contains(punch.Id)).ToArray();
        if (ids.Length != original.Length) throw new ArgumentException("Select original punches for this employee and work date.");
        var timeIn = Convert(line.TimeIn);
        var timeOut = Convert(line.TimeOut);
        var breakStart = Convert(line.BreakStart);
        var breakEnd = Convert(line.BreakEnd);
        var hasBreak = breakStart.HasValue || breakEnd.HasValue;
        var valid = line.Type switch
        {
            DtrCorrectionType.MissingTimeIn => timeIn.HasValue && !timeOut.HasValue && !hasBreak && original.Length == 0 && Missing("In"),
            DtrCorrectionType.MissingTimeOut => !timeIn.HasValue && timeOut.HasValue && !hasBreak && original.Length == 0 && Missing("Out"),
            DtrCorrectionType.MissingBreak => !timeIn.HasValue && !timeOut.HasValue && hasBreak && original.Length == 0,
            DtrCorrectionType.IncorrectTimeIn => timeIn.HasValue && !timeOut.HasValue && !hasBreak && OriginalRole("In"),
            DtrCorrectionType.IncorrectTimeOut => !timeIn.HasValue && timeOut.HasValue && !hasBreak && OriginalRole("Out"),
            DtrCorrectionType.IncorrectBreak => !timeIn.HasValue && !timeOut.HasValue && hasBreak && original.Length is 1 or 2 &&
                original.All(item => AttendanceWorkContextService.PunchRole(item.State) is "BreakStart" or "BreakEnd"),
            DtrCorrectionType.MissingAttendance => timeIn.HasValue && timeOut.HasValue && original.Length == 0 && work.Punches.Length == 0,
            _ => false
        };
        if (!valid || timeIn >= timeOut || breakStart >= breakEnd)
            throw new ArgumentException("Enter the timestamps and original punches required by the selected correction.");
        return new(line.Type, original, timeIn, timeOut, breakStart, breakEnd);

        bool Missing(string role) => !work.Punches.Any(punch => AttendanceWorkContextService.PunchRole(punch.State) == role);
        bool OriginalRole(string role) => original.Length == 1 && AttendanceWorkContextService.PunchRole(original[0].State) == role;
        DateTimeOffset? Convert(DateTime? value)
        {
            if (value is null) return null;
            var time = AttendanceWorkContextService.ValidateTime(value.Value, work);
            if (time > clock.GetUtcNow()) throw new ArgumentException("A correction cannot record a future punch.");
            return time;
        }
    }
}

internal static class AttendanceRuleInput
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static T Read<T>(AttendanceApplication application) where T : class
    {
        try
        {
            if (application.DetailsJson is { } json && JsonSerializer.Deserialize<T>(json, Json) is { } input) return input;
        }
        catch (JsonException) { }
        throw new ArgumentException("Enter valid details for this attendance application type.");
    }
}
