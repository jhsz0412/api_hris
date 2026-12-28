using Microsoft.EntityFrameworkCore;
using Leave.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Scheduling.Application;
using Scheduling.Domain;
using Scheduling.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class SchedulingShiftSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ShiftEditsPreservePriorRevisionsAndRejectStaleAndCrossCompanyWrites()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_SchedulingTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddOrganizationInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<TestScope>();
        services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<ISchedulingAccess>(sp => sp.GetRequiredService<TestScope>());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var organization = sp.GetRequiredService<OrganizationDbContext>();
        var database = sp.GetRequiredService<SchedulingDbContext>();
        await using var legacy = new LeaveDbContext(new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer(connection).Options);

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            var second = new Company { Code = "OTHER", LegalName = "Other Company", DisplayName = "Other Company" };
            using (organization.BeginSetupScope())
            {
                organization.Companies.Add(second);
                await organization.SaveChangesAsync();
            }
            await legacy.Database.MigrateAsync();
            legacy.CompanyWorkweeks.Add(Leave.Domain.CompanyWorkweek.Default(Company.DefaultId));
            var oldHoliday = new Leave.Domain.LeaveHoliday { CompanyId = Company.DefaultId, Date = new(2027, 3, 1), Name = "Legacy holiday" };
            legacy.LeaveHolidays.Add(oldHoliday);
            await legacy.SaveChangesAsync();
            await database.Database.MigrateAsync();
            var configurationService = sp.GetRequiredService<ICompanyCalendarConfiguration>();
            var migrated = await configurationService.ReadAsync(Company.DefaultId, default);
            Assert.True(migrated.Workweek!.Days.Monday);
            Assert.Equal(oldHoliday.Id, Assert.Single(migrated.Holidays).Id);
            var service = sp.GetRequiredService<ShiftService>();
            var input = new ShiftInput("night", "Night shift", new(22, 0), new(6, 0), 1, true, [new(120, 150, false)], null);
            var created = await service.SaveAsync(null, input, default);
            var updated = await service.SaveAsync(created.Id, input with { EndTime = new(5, 0), RowVersion = created.RowVersion }, default);
            Assert.Equal(2, updated.Version);
            Assert.Equal(390, updated.ExpectedMinutes);
            Assert.Equal(new TimeOnly(6, 0), (await database.Shifts.SingleAsync(shift => shift.Id == created.RevisionId)).EndTime);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(created.Id, input with { RowVersion = created.RowVersion }, default));
            Assert.Equal(390, (await service.ResolveAsync(created.Id, new(2027, 1, 4), default)).ExpectedMinutes);

            var patterns = sp.GetRequiredService<PatternService>();
            var inputPattern = new PatternInput("ROT", "Rotation", SchedulePatternKind.Rotating, 2, true,
                [new(1, updated.RevisionId, false), new(2, null, true)], null);
            var pattern = await patterns.SaveAsync(null, inputPattern, default);
            var anchor = new DateOnly(2027, 1, 5);
            var preview = await patterns.PreviewAsync(pattern.Id, anchor, anchor.AddDays(-1), anchor.AddDays(2), default);
            Assert.Equal(new[] { true, false, true, false }, preview.Select(day => day.IsRest));
            Assert.Equal(anchor.AddDays(1), DateOnly.FromDateTime(preview[1].Shift!.Interval.End.Date));
            var latest = await service.SaveAsync(created.Id, input with { EndTime = new(4, 0), RowVersion = updated.RowVersion }, default);
            Assert.Equal(390, Assert.Single(await patterns.PreviewAsync(pattern.Id, anchor, anchor, anchor, default)).Shift!.ExpectedMinutes);
            var revised = await patterns.SaveAsync(pattern.Id, inputPattern with
                { Days = [new(1, latest.RevisionId, false), new(2, null, true)], RowVersion = pattern.RowVersion }, default);
            Assert.Equal(2, revised.Version);
            Assert.Equal(updated.RevisionId, (await database.Patterns.Include(row => row.Days).SingleAsync(row => row.Id == pattern.RevisionId)).Days[0].ShiftRevisionId);

            var schedules = sp.GetRequiredService<EmployeeScheduleService>();
            var employee = OrganizationSeeder.DefaultEmployeeId;
            var targets = await schedules.PreviewTargetsAsync(new(null, OrganizationSeeder.AdminDepartmentId), default);
            Assert.Equal(employee, Assert.Single(targets).Id);
            var assignment = new ScheduleAssignmentInput([employee], revised.RevisionId, anchor, anchor, anchor.AddDays(1), null);
            await schedules.SaveAsync(null, assignment, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.SaveAsync(null, assignment, default));
            var publish = new SchedulePublishInput([employee], anchor, anchor.AddDays(1));
            var plan = await schedules.PublishAsync(publish, true, default);
            Assert.Empty(plan.Errors);
            Assert.All(plan.Days, day => Assert.False(day.IsPublished));
            Assert.Equal(2, (await schedules.PublishAsync(publish, false, default)).Created);
            Assert.Equal(0, (await schedules.PublishAsync(publish, false, default)).Created);
            var calendar = sp.GetRequiredService<IEmployeeScheduleCalendar>();
            var days = await calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor.AddDays(2), default);
            Assert.Equal(new[] { ScheduleDayStatus.Working, ScheduleDayStatus.Rest, ScheduleDayStatus.Missing }, days.Select(day => day.Status));
            Assert.Equal(latest.RevisionId, days[0].ShiftRevisionId);
            Assert.True(Assert.Single(await calendar.ReadAsync(Company.DefaultId, employee, anchor.AddDays(-1), anchor.AddDays(-1), default)).IsLegacy);
            var longShift = await service.SaveAsync(null, input with { Code = "LONG", StartTime = new(23, 30), EndTime = new(23, 0) }, default);
            var longPattern = await patterns.SaveAsync(null,
                new("LONG", "Long rotation", SchedulePatternKind.Rotating, 1, true, [new(1, longShift.RevisionId, false)], null), default);
            var previous = anchor.AddDays(-1);
            await schedules.SaveAsync(null, new([employee], longPattern.RevisionId, previous, previous, previous, null), default);
            var conflict = new SchedulePublishInput([employee], previous, previous);
            Assert.Contains("overlapping", Assert.Single((await schedules.PublishAsync(conflict, true, default)).Errors));
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.PublishAsync(conflict, false, default));
            await configurationService.SaveHolidayAsync(Company.DefaultId, null, anchor, "Company holiday", null, default);
            var holiday = Assert.Single(await calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor, default));
            Assert.Equal(ScheduleDayStatus.Holiday, holiday.Status);
            Assert.Empty(holiday.WorkingIntervals!);
            Assert.NotNull((await database.PublishedDays.SingleAsync(day => day.Id == days[0].RevisionId)).StartsAt);

            sp.GetRequiredService<TestScope>().Selected = second.Id;
            Assert.Empty(await service.ListAsync(default));
            Assert.Empty(await patterns.ListAsync(default));
            Assert.All(await calendar.ReadAsync(second.Id, employee, anchor, anchor.AddDays(1), default),
                day => Assert.Equal(ScheduleDayStatus.Missing, day.Status));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor, default));
            await Assert.ThrowsAsync<ArgumentException>(() => patterns.SaveAsync(null, inputPattern, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(created.Id, input with { RowVersion = updated.RowVersion }, default));
            Assert.Equal(1, (await service.SaveAsync(null, input, default)).Version);
        }
        finally { await database.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestScope : ISchedulingAccess, ICompanyContext
    {
        public Guid Selected { get; set; } = Company.DefaultId;
        public Guid? CompanyId => Selected;
        public bool CanReadCompany(Guid id) => id == Selected;
        public bool CanWriteCompany(Guid id) => id == Selected;
        public SchedulingActor Require(string permission, bool write) => new(Selected, Guid.Empty, null);
    }
}
