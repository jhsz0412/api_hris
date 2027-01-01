using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed class PhilippineHolidaySeeder(SchedulingDbContext db)
{
    private const int Year = 2027;

    // Proclamation No. 1427, s. 2026, section 1.
    // https://lawphil.net/executive/proc/proc2026/proc_1427_2026.html
    // February 25 is a special working day. The two Eid dates require separate proclamations.
    private static readonly (int Month, int Day, string Name)[] RegularHolidays =
    [
        (1, 1, "New Year's Day"),
        (3, 25, "Maundy Thursday"),
        (3, 26, "Good Friday"),
        (4, 9, "Araw ng Kagitingan"),
        (5, 1, "Labor Day"),
        (6, 12, "Independence Day"),
        (8, 30, "National Heroes Day"),
        (11, 30, "Bonifacio Day"),
        (12, 25, "Christmas Day"),
        (12, 30, "Rizal Day")
    ];

    private static readonly (int Month, int Day, string Name)[] SpecialNonWorkingDays =
    [
        (2, 6, "Chinese New Year"),
        (3, 27, "Black Saturday"),
        (8, 21, "Ninoy Aquino Day"),
        (11, 1, "All Saints' Day"),
        (11, 2, "All Souls' Day"),
        (12, 8, "Feast of the Immaculate Conception of Mary"),
        (12, 24, "Christmas Eve"),
        (12, 31, "Last Day of the Year")
    ];

    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var store = new SchedulingStore(db);
        var defaults = RegularHolidays.Select(holiday =>
                (Date: new DateOnly(Year, holiday.Month, holiday.Day), Name: $"{holiday.Name} (Regular Holiday)"))
            .Concat(SpecialNonWorkingDays.Select(holiday =>
                (Date: new DateOnly(Year, holiday.Month, holiday.Day), Name: $"{holiday.Name} (Special Non-Working Day)")))
            .ToArray();

        foreach (var companyId in companyIds.Where(id => id != Guid.Empty).Distinct())
        {
            await store.WriteAsync(companyId, async () =>
            {
                var existing = await store.HolidaysAsync(companyId, new DateOnly(Year, 1, 1), new DateOnly(Year, 12, 31), ct);
                var dates = existing.Select(holiday => holiday.Date).ToHashSet();
                foreach (var (date, name) in defaults)
                {
                    if (!dates.Add(date)) continue;
                    var holiday = new SchedulingHoliday { CompanyId = companyId };
                    holiday.Set(date, name);
                    store.Add(holiday);
                }

                return true;
            }, ct);
        }
    }
}
