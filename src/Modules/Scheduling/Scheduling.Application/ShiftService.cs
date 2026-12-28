using System.ComponentModel.DataAnnotations;
using Scheduling.Domain;
using Organization.Application.Interfaces;

namespace Scheduling.Application;

public static class SchedulingPermissions
{
    public const string ShiftsRead = "scheduling.shifts.read";
    public const string ShiftsManage = "scheduling.shifts.manage";
    public const string PatternsRead = "scheduling.patterns.read";
    public const string PatternsManage = "scheduling.patterns.manage";
    public const string SchedulesRead = "scheduling.schedules.read";
    public const string SchedulesManage = "scheduling.schedules.manage";
    public const string MyScheduleRead = "scheduling.mine.read";
    public const string ChangesRead = "scheduling.changes.read";
    public const string ChangesManage = "scheduling.changes.manage";
    public const string ChangesCancel = "scheduling.changes.cancel";
    public const string ChangesForOthers = "scheduling.changes.apply-for-others";
    public const string OverridesManage = "scheduling.overrides.manage";
}

public sealed record SchedulingActor(Guid CompanyId, Guid UserId, Guid? EmployeeId,
    bool CanApplyForOthers = false, bool CanOverride = false);
public interface ISchedulingAccess
{
    SchedulingActor Require(string permission, bool write);
}
public partial interface ISchedulingStore
{
    Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> work, CancellationToken ct);
    Task<ShiftDefinition[]> ShiftsAsync(Guid companyId, CancellationToken ct);
    Task<ShiftDefinition?> CurrentShiftAsync(Guid companyId, Guid shiftId, bool track, CancellationToken ct);
    void Add(ShiftDefinition shift);
}

public sealed record ShiftInput([Required] string Code, [Required] string Name, [Required] TimeOnly? StartTime,
    [Required] TimeOnly? EndTime, [Required] int? EndDayOffset, bool IsActive, ShiftBreakInput[]? Breaks, byte[]? RowVersion);
public sealed record ShiftDetails(Guid Id, Guid RevisionId, int Version, string Code, string Name,
    TimeOnly StartTime, TimeOnly EndTime, int EndDayOffset, bool IsActive, int ExpectedMinutes,
    ShiftBreakInput[] Breaks, byte[] RowVersion);

public sealed class ShiftService(ISchedulingAccess access, ISchedulingStore store, ILeaveOrganizationDirectory organization)
{
    public async Task<ShiftDetails[]> ListAsync(CancellationToken ct) =>
        (await store.ShiftsAsync(access.Require(SchedulingPermissions.ShiftsRead, false).CompanyId, ct)).Select(Describe).ToArray();

    public async Task<ShiftDetails> GetAsync(Guid id, CancellationToken ct) =>
        Describe(await FindAsync(access.Require(SchedulingPermissions.ShiftsRead, false).CompanyId, id, false, ct));

    public async Task<ResolvedShift> ResolveAsync(Guid id, DateOnly workDate, CancellationToken ct)
    {
        if (workDate == default) throw new ArgumentException("A work date is required.");
        var company = access.Require(SchedulingPermissions.ShiftsRead, false).CompanyId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(company, ct));
        return (await FindAsync(company, id, false, ct)).Resolve(workDate, zone);
    }

    public async Task<ShiftDetails> SaveAsync(Guid? id, ShiftInput input, CancellationToken ct)
    {
        var company = access.Require(SchedulingPermissions.ShiftsManage, true).CompanyId;
        var saved = await store.WriteAsync(company, async () =>
        {
            var old = id is Guid shiftId ? await FindAsync(company, shiftId, true, ct) : null;
            if (old is not null) CheckVersion(old.RowVersion, input.RowVersion);
            var shift = ShiftDefinition.Create(company, id ?? Guid.NewGuid(), (old?.Version ?? 0) + 1, input.Code, input.Name,
                input.StartTime ?? throw new ArgumentException("A start time is required."),
                input.EndTime ?? throw new ArgumentException("An end time is required."),
                input.EndDayOffset ?? throw new ArgumentException("An end day offset is required."),
                input.IsActive, input.Breaks ?? []);
            if ((await store.ShiftsAsync(company, ct)).Any(other => other.ShiftId != id && other.Code == shift.Code))
                throw new InvalidOperationException("That shift code is already in use.");
            old?.Retire();
            store.Add(shift);
            return shift;
        }, ct);
        return Describe(saved);
    }

    internal static void CheckVersion(byte[] current, byte[]? provided)
    {
        if (provided is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(provided)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    internal static ShiftDetails Describe(ShiftDefinition row) => new(row.ShiftId, row.Id, row.Version, row.Code, row.Name,
        row.StartTime, row.EndTime, row.EndDayOffset, row.IsActive, row.ExpectedMinutes,
        row.Breaks.OrderBy(item => item.StartMinute).Select(item => new ShiftBreakInput(item.StartMinute, item.EndMinute, item.IsPaid)).ToArray(), row.RowVersion);

    private async Task<ShiftDefinition> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        await store.CurrentShiftAsync(company, id, track, ct) ?? throw new KeyNotFoundException("Shift not found.");
}
