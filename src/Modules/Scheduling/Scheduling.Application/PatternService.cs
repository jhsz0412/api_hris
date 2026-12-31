using System.ComponentModel.DataAnnotations;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed record PatternInput([Required] string Code, [Required] string Name, SchedulePatternKind Kind,
    int CycleLength, bool IsActive, [Required] PatternDayInput[] Days, byte[]? RowVersion, string? Description = null);
public sealed record PatternDetails(Guid Id, Guid RevisionId, int Version, string Code, string Name,
    SchedulePatternKind Kind, int CycleLength, bool IsActive, PatternDayInput[] Days, byte[] RowVersion,
    string Description = "");
public sealed record PatternPreviewDay(DateOnly WorkDate, int CycleDay, bool IsRest, string? ShiftName, ResolvedShift? Shift,
    string? LineName = null, string? Location = null, bool IsTimeOverridden = false);

public sealed class PatternService(ISchedulingAccess access, ISchedulingStore store, ILeaveOrganizationDirectory organization)
{
    public async Task<PatternDetails[]> ListAsync(CancellationToken ct) =>
        (await store.PatternsAsync(access.Require(SchedulingPermissions.PatternsRead, false).CompanyId, ct)).Select(Describe).ToArray();

    public async Task<PatternDetails> GetAsync(Guid id, CancellationToken ct) =>
        Describe(await FindAsync(access.Require(SchedulingPermissions.PatternsRead, false).CompanyId, id, false, ct));

    public async Task<ShiftDetails[]> OptionsAsync(CancellationToken ct) =>
        (await store.ShiftsAsync(access.Require(SchedulingPermissions.PatternsRead, false).CompanyId, ct))
            .Where(shift => shift.IsActive).Select(ShiftService.Describe).ToArray();

    public async Task<PatternDetails> SaveAsync(Guid? id, PatternInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.PatternsManage, true).CompanyId;
        var pattern = await store.WriteAsync(company, async () =>
        {
            var old = id is Guid patternId ? await FindAsync(company, patternId, true, ct) : null;
            if (old is not null) ShiftService.CheckVersion(old.RowVersion, input.RowVersion);
            var shifts = await ResolveShiftReferencesAsync(company,
                input.Days.Select(day => day.ShiftRevisionId).OfType<Guid>().Distinct().ToArray(), ct);
            var next = SchedulePattern.Create(company, id ?? Guid.NewGuid(), (old?.Version ?? 0) + 1, input.Code,
                input.Name, input.Kind, input.CycleLength, input.IsActive, input.Days, input.Description, shifts);
            if ((await store.PatternsAsync(company, ct)).Any(row => row.PatternId != id && row.Code == next.Code))
                throw new InvalidOperationException("That pattern code is already in use.");
            var previous = old?.Days.Select(day => day.ShiftRevisionId).ToHashSet();
            if (shifts.Values.Any(shift => (!shift.IsCurrent || !shift.IsActive) && previous?.Contains(shift.Id) != true))
                throw new ArgumentException("Select current, active shifts for new pattern entries.");
            old?.Retire();
            store.Add(next);
            return next;
        }, ct);
        return Describe(pattern);
    }

    public async Task<PatternPreviewDay[]> PreviewAsync(Guid id, DateOnly anchor, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.PatternsRead, false).CompanyId;
        ValidateRange(from, to, 93);
        if (anchor == default) throw new ArgumentException("A cycle anchor date is required.");
        var pattern = await FindAsync(company, id, false, ct);
        var shifts = await ResolveReferencesAsync(company, [pattern], ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(company, ct));
        return Enumerable.Range(from.DayNumber, to.DayNumber - from.DayNumber + 1).Select(day =>
            ResolveDay(pattern, DateOnly.FromDayNumber(day), anchor, shifts, zone)).ToArray();
    }

    internal static PatternPreviewDay ResolveDay(SchedulePattern pattern, DateOnly date, DateOnly anchor,
        IReadOnlyDictionary<Guid, ShiftDefinition> shifts, TimeZoneInfo zone)
    {
        var cycle = pattern.CycleDay(date, anchor);
        var day = pattern.Days.SingleOrDefault(item => item.DayNumber == cycle)
            ?? throw new InvalidOperationException("The schedule pattern has missing cycle coverage.");
        if (day.ShiftRevisionId is not Guid shiftId)
            return new(date, cycle, true, null, null, day.LineName, day.Location, false);
        var shift = shifts[shiftId];
        var resolved = day.StartTimeOverride is TimeOnly start && day.EndTimeOverride is TimeOnly end
            ? shift.ResolveWithTimeOverride(date, zone, start, end, day.EndDayOffsetOverride ?? 0)
            : shift.Resolve(date, zone);
        var name = string.IsNullOrWhiteSpace(day.LineName) ? shift.Name : day.LineName;
        return new(date, cycle, false, name, resolved, day.LineName, day.Location, day.StartTimeOverride.HasValue);
    }

    internal async Task<Dictionary<Guid, ShiftDefinition>> ResolveReferencesAsync(Guid company, IEnumerable<SchedulePattern> patterns,
        CancellationToken ct)
    {
        var ids = patterns.SelectMany(pattern => pattern.Days).Select(day => day.ShiftRevisionId).OfType<Guid>().Distinct().ToArray();
        return await ResolveShiftReferencesAsync(company, ids, ct);
    }

    private async Task<Dictionary<Guid, ShiftDefinition>> ResolveShiftReferencesAsync(Guid company, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var shifts = await store.ShiftRevisionsAsync(company, ids, ct);
        if (shifts.Length != ids.Length) throw new ArgumentException("A shift revision does not belong to this company.");
        return shifts.ToDictionary(shift => shift.Id);
    }

    internal static void ValidateRange(DateOnly from, DateOnly to, int maximum)
    {
        if (from == default || to < from || to.DayNumber - from.DayNumber >= maximum)
            throw new ArgumentException($"Select a date range of 1 to {maximum} days.");
    }

    private async Task<SchedulePattern> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        await store.CurrentPatternAsync(company, id, track, ct) ?? throw new KeyNotFoundException("Schedule pattern not found.");

    private static PatternDetails Describe(SchedulePattern row) => new(row.PatternId, row.Id, row.Version, row.Code,
        row.Name, row.Kind, row.CycleLength, row.IsActive, row.Days.OrderBy(day => day.DayNumber)
            .Select(day => new PatternDayInput(day.DayNumber, day.ShiftRevisionId, day.ShiftRevisionId is null,
                day.LineName, day.Location, day.StartTimeOverride, day.EndTimeOverride, day.EndDayOffsetOverride)).ToArray(),
        row.RowVersion, row.Description);
}
