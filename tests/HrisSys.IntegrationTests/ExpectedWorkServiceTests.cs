using Organization.Application.Interfaces;
using Timekeeping.Application;
using Timekeeping.Domain;

namespace HrisSys.IntegrationTests;

public sealed class ExpectedWorkServiceTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid VisibleEmployee = Guid.NewGuid();
    private static readonly Guid HiddenEmployee = Guid.NewGuid();
    private static readonly DateOnly From = new(2027, 1, 4);
    private static readonly DateOnly To = new(2027, 1, 6);

    [Fact]
    public async Task OfficialBusinessUsesPublishedWorkingMinutesAndRejectsOverlappingAbsence()
    {
        var start = new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.FromHours(8));
        var day = new ExpectedWorkDay(VisibleEmployee, From, ExpectedWorkStatus.Working, true, Guid.NewGuid(), "DAY",
            "Day shift", "Day", "Fixed", 1, false, "Asia/Manila", start, start.AddHours(9), 480, [],
            [new(start, start.AddHours(4)), new(start.AddHours(5), start.AddHours(9))], null, null, [], null, null);
        var organization = new FakeOrganization();
        var conflicts = new TestConflicts();
        var rule = new OfficialBusinessRules(new(new FakeSource(day), organization, organization, new TestRaw()), new TestCategories(), conflicts);
        var app = new AttendanceApplication { CompanyId = CompanyId, EmployeeId = VisibleEmployee, Type = AttendanceApplicationType.OfficialBusiness };
        app.Edit(null, From, From, "Visit client", null, null,
            """{"portion":4,"category":"Client Meeting","location":"Site A","organization":"Client A","purpose":"Meeting","activities":"Visit","fromTime":"11:00:00","toTime":"14:00:00"}""");
        var preview = Assert.IsType<AuthorizedWorkSnapshot>(await rule.PreviewAsync(app, default));
        Assert.Equal(120, preview.RequestedMinutes);
        Assert.Equal(2, preview.Windows.Length);
        conflicts.Blocked = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => rule.PreviewAsync(app, default));
    }

    [Fact]
    public async Task RemoteWorkFollowsFlexibleOvernightWindowAndRequiredBreak()
    {
        var start = new DateTimeOffset(2027, 1, 4, 20, 0, 0, TimeSpan.FromHours(8));
        var day = new ExpectedWorkDay(VisibleEmployee, From, ExpectedWorkStatus.Working, true, Guid.NewGuid(), "NIGHT",
            "Night shift", "Night", "Flexible", 1, true, "Asia/Manila", start, start.AddHours(9), 480,
            [new(start.AddHours(4), start.AddHours(5), false, false)], [new(start, start.AddHours(9))],
            new(start, start.AddHours(1), start.AddHours(10), start.AddHours(2), start.AddHours(4), 480, "Flexible"),
            null, [], null, null);
        var organization = new FakeOrganization();
        var rule = new RemoteWorkRules(new(new FakeSource(day), organization, organization, new TestRaw()), new TestCategories(), new TestConflicts());
        var app = new AttendanceApplication { CompanyId = CompanyId, EmployeeId = VisibleEmployee, Type = AttendanceApplicationType.RemoteWork };
        app.Edit(null, From, From, "Remote work", null, null,
            """{"portion":1,"category":"Work From Home","location":"Home","activities":"Review","fromTime":"21:00:00","toTime":"06:00:00","endDayOffset":1,"breakStart":"01:00:00","breakEnd":"02:00:00","breakStartDayOffset":1,"breakEndDayOffset":1}""");
        var preview = Assert.IsType<AuthorizedWorkSnapshot>(await rule.PreviewAsync(app, default));
        Assert.Equal(480, preview.RequestedMinutes);
        Assert.Equal(start.AddHours(5), Assert.Single(preview.Days).PlannedBreak!.Start);
        Assert.Equal(2, preview.Windows.Length);
        app.Edit(null, From, From, "Remote work", null, null,
            """{"portion":1,"category":"Work From Home","location":"Home","activities":"Review","fromTime":"21:00:00","toTime":"06:00:00","endDayOffset":1}""");
        await Assert.ThrowsAsync<ArgumentException>(() => rule.PreviewAsync(app, default));
    }

    [Fact]
    public async Task RestDayWorkValidatesClassificationBreakAndOvertimeConflict()
    {
        var day = new ExpectedWorkDay(VisibleEmployee, From, ExpectedWorkStatus.Rest, true, Guid.NewGuid(), null,
            null, null, null, null, false, "Asia/Manila", null, null, 0, [], [], null, null, [], null, null);
        var organization = new FakeOrganization();
        var source = new FakeSource(day);
        var conflicts = new TestConflicts();
        var rules = new RestDayWorkRules(new(source, organization, organization, new TestRaw()), source, conflicts);
        var app = new AttendanceApplication { CompanyId = CompanyId, EmployeeId = VisibleEmployee, Type = AttendanceApplicationType.RestDayWork };
        app.Edit(null, From, From, "Rest day work", null, null,
            """{"fromTime":"22:00:00","toTime":"02:00:00","endDayOffset":1,"breakMinutes":30,"activities":"Inventory","requiresOvertime":true}""");
        var preview = Assert.IsType<RestDayWorkSnapshot>(await rules.PreviewAsync(app, default));
        Assert.Equal(210, preview.RequestedMinutes);
        Assert.True(preview.RequiresOvertime);
        conflicts.OvertimeBlocked = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => rules.PreviewAsync(app, default));
        var working = new FakeSource(day with { Status = ExpectedWorkStatus.Working });
        var invalid = new RestDayWorkRules(new(working, organization, organization, new TestRaw()), working, conflicts);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invalid.PreviewAsync(app, default));
    }

    [Fact]
    public void TardinessEstimateNeedsTaggedTimeInAndRespectsGraceBaseline()
    {
        var start = new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.FromHours(8));
        var end = start.AddHours(8);
        var schedule = new ExpectedWorkDay(VisibleEmployee, From, ExpectedWorkStatus.Working, true, Guid.NewGuid(),
            "DAY", "Day shift", "Day", "Fixed", 1, false, "Asia/Manila", start, end, 480, [], [], null,
            new(start, end, true, 10, true, 0, 0, start.AddMinutes(10)), [], null, null);
        var unknown = new AttendancePunch("one", "unknown", start.AddMinutes(5), "test", null);
        var tagged = new AttendancePunch("two", "0", start.AddMinutes(25), "test", null);
        Assert.Null(new AttendanceWorkContext(schedule, [unknown], "Asia/Manila").Arrival);
        Assert.Equal(15, new AttendanceWorkContext(schedule, [unknown, tagged], "Asia/Manila").Arrival!.Minutes);
        Assert.Equal(0, new AttendanceWorkContext(schedule, [tagged with { Time = start.AddMinutes(10) }], "Asia/Manila").Arrival!.Minutes);
    }

    [Fact]
    public async Task ReadsVisibleExpectedWorkAndScopesEmployeeRequests()
    {
        var source = new FakeSource();
        var service = new ExpectedWorkService(new FakeAccess(), new FakeScopes(),
            new FakeOrganization(), source);

        var all = await service.ListAsync(new ExpectedWorkQuery { FromDate = From, ToDate = To }, default);
        Assert.Equal(CompanyId, all.CompanyId);
        Assert.Equal("Asia/Manila", all.TimeZoneId);
        Assert.Equal(2, all.Days.Length);
        Assert.Equal([VisibleEmployee, HiddenEmployee], source.Requested.ToArray());

        source.Requested.Clear();
        var requested = await service.ListAsync(new ExpectedWorkQuery
            { EmployeeId = VisibleEmployee, FromDate = From, ToDate = To }, default);
        Assert.Single(requested.Days);
        Assert.Equal([VisibleEmployee], source.Requested);

        source.Requested.Clear();
        Assert.Empty((await service.ListAsync(new ExpectedWorkQuery
            { EmployeeId = Guid.NewGuid(), FromDate = From, ToDate = To }, default)).Days);
        Assert.Empty(source.Requested);
    }

    [Fact]
    public async Task RejectsInvalidRangesAndScopedEmployeesOutsideVisibility()
    {
        var source = new FakeSource();
        var service = new ExpectedWorkService(new FakeAccess(), new FakeScopes(global: false),
            new FakeOrganization(), source);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(
            new ExpectedWorkQuery { FromDate = default, ToDate = To }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(
            new ExpectedWorkQuery { FromDate = To, ToDate = From }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(
            new ExpectedWorkQuery { FromDate = From, ToDate = From.AddDays(93) }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(
            new ExpectedWorkQuery { EmployeeId = Guid.Empty, FromDate = From, ToDate = To }, default));

        source.Requested.Clear();
        Assert.Empty((await service.ListAsync(new ExpectedWorkQuery
            { EmployeeId = HiddenEmployee, FromDate = From, ToDate = To }, default)).Days);
        Assert.Empty(source.Requested);

        var scoped = await service.ListAsync(new ExpectedWorkQuery { FromDate = From, ToDate = To }, default);
        Assert.Single(scoped.Days);
        Assert.Equal(VisibleEmployee, scoped.Days[0].EmployeeId);
        Assert.Equal([VisibleEmployee], source.Requested);
    }

    private sealed class FakeAccess : ITimekeepingAccess
    {
        public TimekeepingActor RequireAttendanceRead() => new(CompanyId, Guid.NewGuid(), VisibleEmployee);
    }

    private sealed class FakeScopes(bool global = true) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Resolve(string permission = "employees.read") => new(global, VisibleEmployee,
            !global, false, global ? [] : [Guid.NewGuid()]);
    }

    private sealed class FakeOrganization : ITimekeepingOrganizationDirectory, ILeaveOrganizationDirectory
    {
        public Task<LeaveOrganizationEmploymentType[]> EmploymentTypesAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult<LeaveOrganizationEmploymentType[]>([]);
        public Task<LeaveOrganizationEmployment[]> EmploymentsAsync(Guid companyId, DateOnly date, Guid[]? ids, CancellationToken ct) =>
            Task.FromResult<LeaveOrganizationEmployment[]>([new(VisibleEmployee, Guid.NewGuid(), null, Guid.NewGuid(), "E-1", "Employee", true)]);
        public Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<TimekeepingOrganizationCompany> CompanyAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new TimekeepingOrganizationCompany("Company", "Asia/Manila"));
        public Task<Dictionary<string, Guid>> ResolveBiometricEmployeesAsync(Guid companyId, string[] biometricsIds,
            CancellationToken ct) => Task.FromResult(new Dictionary<string, Guid>());
        public Task<Guid[]> VisibleEmployeeIdsAsync(Guid companyId, EmployeeReadScope scope, CancellationToken ct) =>
            Task.FromResult(scope.HasGlobalAccess ? new[] { VisibleEmployee, HiddenEmployee } : new[] { VisibleEmployee });
        public Task<TimekeepingOrganizationEmployee[]> VisibleEmployeesAsync(Guid companyId, EmployeeReadScope scope,
            CancellationToken ct) => Task.FromResult(VisibleEmployeeIdsAsync(companyId, scope, ct).Result
            .Select(id => new TimekeepingOrganizationEmployee(id, "E-" + id.ToString("N")[..6], "Employee", null)).ToArray());
        public Task<Dictionary<Guid, TimekeepingOrganizationEmployee>> EmployeesByIdsAsync(Guid companyId,
            Guid[] employeeIds, CancellationToken ct)
        {
            var known = new Dictionary<Guid, TimekeepingOrganizationEmployee>
            {
                [VisibleEmployee] = new(VisibleEmployee, "E-VISIBLE", "Visible Employee", null),
                [HiddenEmployee] = new(HiddenEmployee, "E-HIDDEN", "Hidden Employee", null)
            };
            return Task.FromResult(employeeIds.Where(known.ContainsKey).ToDictionary(id => id, id => known[id]));
        }
    }

    private sealed class FakeSource(ExpectedWorkDay? day = null) : IExpectedWorkSource
    {
        public List<Guid> Requested { get; } = [];
        public Task<ExpectedWorkDay[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to,
            CancellationToken ct)
        {
            Requested.Add(employeeId);
            return Task.FromResult(new[]
            {
                day ?? new ExpectedWorkDay(employeeId, from, ExpectedWorkStatus.Working, true, Guid.NewGuid(), "DAY",
                    "Day shift", "Day", "Fixed", 1, false, "Asia/Manila", null, null, 480, [], [], null, null, [], null, null)
            });
        }
    }

    private sealed class TestRaw : IAttendanceRawEvidence
    {
        public Task<RawAttendanceTransaction[]> BetweenAsync(Guid company, Guid employee, DateTime startUtc, DateTime endUtc, CancellationToken ct)
            => Task.FromResult<RawAttendanceTransaction[]>([]);
    }
    private sealed class TestCategories : IAttendanceCategoryCatalog
    {
        public string[] List(Guid company, AttendanceApplicationType type) => ["Client Meeting", "Work From Home"];
    }
    private sealed class TestConflicts : IAttendanceWorkConflicts
    {
        public bool Blocked { get; set; }
        public bool OvertimeBlocked { get; set; }
        public Task<bool> LeaveAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct)
            => Task.FromResult(Blocked);
        public Task<bool> OvertimeAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct)
            => Task.FromResult(OvertimeBlocked);
    }
}
