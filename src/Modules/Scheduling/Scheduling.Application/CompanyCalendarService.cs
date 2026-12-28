using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed record WorkweekSnapshot(WorkweekDays Days, byte[] RowVersion);
public sealed record HolidaySnapshot(Guid Id, DateOnly Date, string Name, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);
public sealed record CompanyCalendarSnapshot(WorkweekSnapshot? Workweek, HolidaySnapshot[] Holidays);

/// <summary>Company calendar operations for an authorized module in the selected company.</summary>
public interface ICompanyCalendarConfiguration
{
    Task<CompanyCalendarSnapshot> ReadAsync(Guid company, CancellationToken ct);
    Task<WorkweekSnapshot> SaveWorkweekAsync(Guid company, WorkweekDays input, byte[]? version, CancellationToken ct);
    Task<HolidaySnapshot> SaveHolidayAsync(Guid company, Guid? id, DateOnly date, string name, byte[]? version, CancellationToken ct);
    Task<bool> DeleteHolidayAsync(Guid company, Guid id, byte[]? version, CancellationToken ct);
}

public partial interface ISchedulingStore
{
    Task<SchedulingWorkweek?> WorkweekAsync(Guid company, bool track, CancellationToken ct);
    Task<SchedulingHoliday[]> HolidaysAsync(Guid company, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<SchedulingHoliday?> HolidayAsync(Guid company, Guid id, CancellationToken ct);
    Task<DateOnly?> FirstScheduledDateAsync(Guid company, Guid employee, CancellationToken ct);
    void Add(SchedulingWorkweek week);
    void Add(SchedulingHoliday holiday);
    void Remove(SchedulingHoliday holiday);
}

public sealed class CompanyCalendarService(ISchedulingStore store, ICompanyContext context) : ICompanyCalendarConfiguration
{
    public async Task<CompanyCalendarSnapshot> ReadAsync(Guid company, CancellationToken ct)
    {
        Ensure(company, false);
        var week = await store.WorkweekAsync(company, false, ct);
        return new(week is null ? null : new(week.Days, week.RowVersion),
            (await store.HolidaysAsync(company, null, null, ct)).Select(Describe).ToArray());
    }

    public async Task<WorkweekSnapshot> SaveWorkweekAsync(Guid company, WorkweekDays input, byte[]? version, CancellationToken ct)
    {
        Ensure(company, true);
        var week = await store.WriteAsync(company, async () =>
        {
            var existing = await store.WorkweekAsync(company, true, ct);
            if (existing is null)
            {
                if (version is { Length: > 0 }) throw new InvalidOperationException("Record changed. Reload and try again.");
                existing = new SchedulingWorkweek { CompanyId = company };
                store.Add(existing);
            }
            else ShiftService.CheckVersion(existing.RowVersion, version);
            existing.Set(input);
            return existing;
        }, ct);
        return new(week.Days, week.RowVersion);
    }

    public async Task<HolidaySnapshot> SaveHolidayAsync(Guid company, Guid? id, DateOnly date, string name, byte[]? version, CancellationToken ct)
    {
        Ensure(company, true);
        var saved = await store.WriteAsync(company, async () =>
        {
            var holiday = id is Guid key ? await store.HolidayAsync(company, key, ct) ??
                throw new KeyNotFoundException("Holiday not found.") : new SchedulingHoliday { CompanyId = company };
            if (id.HasValue) ShiftService.CheckVersion(holiday.RowVersion, version);
            holiday.Set(date, name);
            if ((await store.HolidaysAsync(company, date, date, ct)).Any(other => other.Id != id))
                throw new InvalidOperationException("A holiday already exists on that date.");
            if (!id.HasValue) store.Add(holiday);
            return holiday;
        }, ct);
        return Describe(saved);
    }

    public Task<bool> DeleteHolidayAsync(Guid company, Guid id, byte[]? version, CancellationToken ct)
    {
        Ensure(company, true);
        return store.WriteAsync(company, async () =>
        {
            var holiday = await store.HolidayAsync(company, id, ct) ?? throw new KeyNotFoundException("Holiday not found.");
            ShiftService.CheckVersion(holiday.RowVersion, version);
            store.Remove(holiday);
            return true;
        }, ct);
    }

    private void Ensure(Guid company, bool write)
    {
        if (context.CompanyId != company || !(write ? context.CanWriteCompany(company) : context.CanReadCompany(company)))
            throw new UnauthorizedAccessException();
    }

    private static HolidaySnapshot Describe(SchedulingHoliday holiday) =>
        new(holiday.Id, holiday.Date, holiday.Name, holiday.CreatedAtUtc, holiday.UpdatedAtUtc, holiday.RowVersion);
}
