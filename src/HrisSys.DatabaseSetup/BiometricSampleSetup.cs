using Identity.Application.Services;
using Identity.Infrastructure.Persistence;
using Leave.Application;
using Leave.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Scheduling.Application;
using Scheduling.Domain;
using Scheduling.Infrastructure;
using Timekeeping.Application;
using Timekeeping.Infrastructure;
using Timekeeping.Infrastructure.Persistence;
using Timekeeping.Infrastructure.Repositories;

namespace HrisSys.DatabaseSetup;

internal static class BiometricSampleSetup
{
    internal static readonly DateOnly From = new(2026, 12, 1);
    internal static readonly DateOnly To = new(2026, 12, 16);

    internal static async Task SeedAsync(IConfiguration config, OrganizationDbContext organization,
        IdentityDbContext identity, TimekeepingDbContext timekeeping, CancellationToken ct = default)
    {
        var admin = AdministrationService.AdministratorId;
        var linked = await identity.Users.Where(user => user.Id == admin || user.Username == "ADMINISTRATOR")
            .Select(user => new { user.Id, user.EmployeeId }).ToArrayAsync(ct);
        var adminUsers = linked.Select(user => user.Id).ToArray();
        var memberships = await identity.CompanyMemberships.Where(item => !item.IsService && adminUsers.Contains(item.PrincipalId))
            .Select(item => item.EmployeeId).ToArrayAsync(ct);
        var excluded = linked.Select(user => user.EmployeeId).Concat(memberships).OfType<Guid>().ToHashSet();
        excluded.Add(OrganizationSeeder.DefaultEmployeeId);

        var directory = new TimekeepingOrganizationDirectory(organization);
        var importer = new RawAttendanceImportService(new LocalRawAttendanceSource(timekeeping), directory,
            new RawAttendanceRepository(timekeeping), TimeProvider.System);
        var seeder = new SimulationAttendanceSeeder(importer);
        var services = new ServiceCollection();
        services.AddOrganizationInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        services.AddLeaveInfrastructure(config);
        services.AddScoped<SampleCompany>();
        services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<SampleCompany>());
        await using var provider = services.BuildServiceProvider();
        var companies = await organization.Companies.IgnoreQueryFilters().Where(company => company.IsActive)
            .Select(company => new { company.Id, company.Code, company.TimeZone }).ToArrayAsync(ct);
        foreach (var company in companies.OrderBy(company => company.Code))
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider;
            service.GetRequiredService<SampleCompany>().CompanyId = company.Id;
            var roster = service.GetRequiredService<ILeaveOrganizationDirectory>();
            var schedules = service.GetRequiredService<IEmployeeScheduleCalendar>();
            var leave = service.GetRequiredService<IApprovedLeaveCoverageReader>();
            var calendar = await service.GetRequiredService<ICompanyCalendarConfiguration>().ReadAsync(company.Id, ct);
            var holidays = calendar.Holidays.Select(holiday => holiday.Date).ToHashSet();
            var zone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone);
            var eligible = new Dictionary<Guid, HashSet<DateOnly>>();
            for (var date = From; date <= To; date = date.AddDays(1))
            {
                foreach (var employee in await roster.EmploymentsAsync(company.Id, date, null, ct))
                {
                    if (!employee.IsEligible || excluded.Contains(employee.EmployeeId)) continue;
                    if (!eligible.TryGetValue(employee.EmployeeId, out var days))
                        eligible.Add(employee.EmployeeId, days = []);
                    days.Add(date);
                }
            }
            var codes = await new OrganizationSeeder(organization).EnsureSampleBiometricIdsAsync(company.Id, eligible.Keys.ToArray(), ct);
            var plans = new List<SimulatedWorkday>();
            var earliest = From.AddDays(-1).ToDateTime(TimeOnly.MinValue);
            var latest = To.AddDays(2).ToDateTime(TimeOnly.MinValue);
            var recorded = (await timekeeping.RawAttendanceTransactions.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.CompanyId == company.Id && row.SourceSystem != SimulationAttendanceSeeder.SourceSystemName &&
                    row.PunchTimeUtc >= earliest && row.PunchTimeUtc < latest)
                .Select(row => new { row.EmployeeId, row.EmpCode, row.PunchTimeUtc }).ToArrayAsync(ct))
                .ToLookup(row => row.EmpCode, StringComparer.Ordinal);
            foreach (var (employee, eligibleDates) in eligible)
            {
                var code = codes[employee];
                var schedule = await schedules.ReadPublishedAsync(company.Id, employee, From, To, ct);
                var absences = await leave.ReadApprovedAsync(company.Id, employee, From.AddDays(-1), To.AddDays(1), ct);
                foreach (var day in schedule.Where(day => eligibleDates.Contains(day.WorkDate)))
                {
                    DateTimeOffset start;
                    DateTimeOffset end;
                    if (day.IsPublished)
                    {
                        if (day.Status != ScheduleDayStatus.Working || day.StartsAt is not { } startsAt || day.EndsAt is not { } endsAt)
                            continue;
                        (start, end) = (startsAt, endsAt);
                    }
                    else
                    {
                        var weekday = day.WorkDate.DayOfWeek;
                        if (holidays.Contains(day.WorkDate) || !(calendar.Workweek?.Days.WorksOn(weekday) ??
                            (weekday is >= DayOfWeek.Monday and <= DayOfWeek.Friday))) continue;
                        start = At(day.WorkDate, 8, zone);
                        end = At(day.WorkDate, 17, zone);
                    }
                    if (absences.Any(item => item.Day.Date == day.WorkDate ||
                        item.Day.CoveredIntervals?.Any(interval => interval.Start < end && start < interval.End) == true))
                        continue;
                    if (recorded[code].Any(row => (row.EmployeeId == employee || row.EmployeeId is null) &&
                        row.PunchTimeUtc >= start.AddHours(-2).UtcDateTime && row.PunchTimeUtc <= end.AddHours(2).UtcDateTime))
                        continue;
                    plans.Add(new(employee, code, day.WorkDate, start, end));
                }
            }
            var result = await seeder.SeedAsync(company.Id, zone, plans, ct);
            if (result.Unmatched != 0) throw new InvalidOperationException("A simulated punch failed employee mapping.");
            Console.WriteLine($"{company.Code} simulated biometrics: {eligible.Count} eligible employees, " +
                $"{plans.Select(plan => plan.EmployeeId).Distinct().Count()} with punches, {plans.Count} work dates, " +
                $"{result.Imported} imported, {result.Skipped} already present.");
        }
    }

    private static DateTimeOffset At(DateOnly date, int hour, TimeZoneInfo zone)
    {
        var time = date.ToDateTime(new TimeOnly(hour, 0));
        return new(time, zone.GetUtcOffset(time));
    }

    private sealed class SampleCompany : ICompanyContext
    {
        public Guid? CompanyId { get; set; }
        public bool CanReadCompany(Guid companyId) => companyId == CompanyId;
        public bool CanWriteCompany(Guid companyId) => false;
    }
}
