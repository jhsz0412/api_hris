using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed class SchedulingReferenceSeeder(SchedulingDbContext db)
{
    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        var store = new SchedulingStore(db);
        foreach (var companyId in companyIds.Where(id => id != Guid.Empty).Distinct())
        {
            await store.WriteAsync(companyId, async () =>
            {
                // A renamed shift still has its original code in its revision history.
                var existingCodes = (await db.Shifts.AsNoTracking()
                    .Where(shift => shift.CompanyId == companyId)
                    .Select(shift => shift.Code).Distinct().ToArrayAsync(ct))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var shift in CreateDefaults(companyId))
                {
                    if (existingCodes.Add(shift.Code)) store.Add(shift);
                }

                return true;
            }, ct);
        }
    }

    private static ShiftDefinition[] CreateDefaults(Guid companyId) =>
    [
        ShiftDefinition.Create(companyId, Guid.NewGuid(), 1, "STANDARD-DAY", "Standard Day Shift",
            new TimeOnly(8, 0), new TimeOnly(17, 0), endDayOffset: 0, active: false,
            breaks: [new ShiftBreakInput(240, 300, IsPaid: false)],
            description: "Fixed day shift with an unpaid lunch break from 12:00 to 13:00."),
        ShiftDefinition.Create(companyId, Guid.NewGuid(), 1, "OVERNIGHT", "Overnight Shift",
            new TimeOnly(22, 0), new TimeOnly(7, 0), endDayOffset: 1, active: false,
            breaks: [new ShiftBreakInput(240, 300, IsPaid: false)],
            description: "Fixed overnight shift with an unpaid break from 02:00 to 03:00 the next day.",
            shiftType: ShiftType.Night),
        ShiftDefinition.Create(companyId, Guid.NewGuid(), 1, "FLEXIBLE", "Flexible Day Shift",
            new TimeOnly(8, 0), new TimeOnly(17, 0), endDayOffset: 0, active: false,
            breaks: [new ShiftBreakInput(240, 300, IsPaid: false)],
            description: "Eight working hours with a flexible start and a fixed unpaid lunch break from 12:00 to 13:00.",
            shiftType: ShiftType.Flexible, schedulingMode: SchedulingMode.FlexibleDuration,
            flexible: new FlexibleSettingsInput(480, new TimeOnly(7, 0), new TimeOnly(10, 0), new TimeOnly(19, 0)))
    ];
}
