using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Timekeeping.Application;
using Timekeeping.Infrastructure;
using Timekeeping.Infrastructure.Persistence;
using Timekeeping.Infrastructure.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class BiometricAttendanceTests
{
    private static async Task<(OrganizationDbContext Db, DbContextOptions<OrganizationDbContext> Options,
        OrganizationRepository Repository, EmployeeService Service)> CreateOrganizationAsync(string? database = null)
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(database ?? Guid.NewGuid().ToString()).Options;
        var db = new OrganizationDbContext(options);
        await OrganizationTestSeeder.SeedAsync(db);
        var repository = new OrganizationRepository(db);
        return (db, options, repository, new EmployeeService(repository));
    }

    private static EmployeeRequest EmployeeInput(string number, string? biometricsId = null, Guid? departmentId = null,
        Guid? positionId = null, Guid? employmentTypeId = null, Guid? employmentStatusId = null,
        Guid? reportsTo = null, string? firstName = null, string? lastName = null, byte[]? rowVersion = null) => new()
    {
        EmployeeNumber = number,
        FirstName = firstName ?? "Test",
        LastName = lastName ?? number,
        BiometricsId = biometricsId,
        DepartmentId = departmentId ?? OrganizationSeeder.HrDepartmentId,
        PositionId = positionId ?? OrganizationSeeder.HrOfficerPositionId,
        ReportsToEmployeeId = reportsTo,
        EmploymentTypeId = employmentTypeId ?? OrganizationSeeder.PermanentTypeId,
        EmploymentStatusId = employmentStatusId ?? OrganizationSeeder.ActiveStatusId,
        OriginalHireDate = new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
        RowVersion = rowVersion
    };

    private static TimekeepingDbContext CreateTimekeepingDb(string? database = null) =>
        new(new DbContextOptionsBuilder<TimekeepingDbContext>()
            .UseInMemoryDatabase(database ?? Guid.NewGuid().ToString()).Options);

    private static RawAttendanceImportService CreateImport(OrganizationDbContext organization,
        TimekeepingDbContext timekeeping, TimeProvider clock) =>
        new(new LocalRawAttendanceSource(timekeeping),
            new TimekeepingOrganizationDirectory(organization),
            new RawAttendanceRepository(timekeeping), clock);

    private static async Task<(Company Company, Employee Employee)> AddSecondCompanyEmployeeAsync(
        OrganizationDbContext db, string biometricsId, string employeeNumber)
    {
        var company = new Company { Id = Guid.NewGuid(), Code = "B", LegalName = "Company B", DisplayName = "B" };
        company.Validate();
        var department = new Department { CompanyId = company.Id, Code = "OPS", Name = "B Operations" };
        department.Validate();
        var position = new Position { CompanyId = company.Id, Code = "STAFF", Title = "Staff", IsActive = true };
        position.Validate();
        var type = new EmploymentType { CompanyId = company.Id, Code = "REG", Name = "Regular", IsActive = true };
        type.Validate();
        var status = new EmploymentStatus
        {
            CompanyId = company.Id, Code = "ACTIVE", Name = "Active", IsActive = true, AllowsAccess = true
        };
        status.Validate();
        var employee = new Employee
        {
            CompanyId = company.Id,
            EmployeeNumber = employeeNumber,
            FirstName = "Bea",
            LastName = "Second",
            BiometricsId = biometricsId,
            DepartmentId = department.Id,
            PositionId = position.Id,
            EmploymentTypeId = type.Id,
            EmploymentStatusId = status.Id,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        employee.Validate();
        using var setup = db.BeginSetupScope();
        db.Companies.Add(company);
        db.Departments.Add(department);
        db.Positions.Add(position);
        db.EmploymentTypes.Add(type);
        db.EmploymentStatuses.Add(status);
        db.DepartmentPositions.Add(new DepartmentPosition
        {
            CompanyId = company.Id,
            DepartmentId = department.Id,
            PositionId = position.Id,
            IsActive = true
        });
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return (company, employee);
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedCompanyContext(Guid companyId) : ICompanyContext
    {
        public Guid? CompanyId => companyId;
        public bool CanReadCompany(Guid id) => id == companyId;
        public bool CanWriteCompany(Guid id) => id == companyId;
        public bool CanManageEmployment(Guid id) => id == companyId;
    }

    private sealed class FixedAccess(Guid companyId) : ITimekeepingAccess
    {
        public TimekeepingActor RequireAttendanceRead() => new(companyId, Guid.NewGuid(), null);
    }

    private sealed class FixedScopeResolver(EmployeeReadScope scope) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Resolve(string permission = "employees.read") => scope;
    }

    [Fact]
    public async Task BiometricIdPreservesLeadingZerosAuditsAndIsSearchable()
    {
        var (db, _, _, service) = await CreateOrganizationAsync();
        await using var _ = db;
        var actor = Guid.NewGuid();
        var created = await service.SaveAsync(null, EmployeeInput("BIO-001", " 000123 "), actor, default);
        Assert.Equal("000123", created.BiometricsId);

        var stored = await db.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == created.Id);
        Assert.Equal("000123", stored.BiometricsId);
        var assignment = await db.EmployeeBiometricIdAssignments.IgnoreQueryFilters()
            .SingleAsync(a => a.EmployeeId == created.Id);
        Assert.Equal("000123", assignment.BiometricsId);
        Assert.Equal(Company.DefaultId, assignment.CompanyId);
        Assert.Equal(actor, assignment.AssignedByUserId);

        var audits = await db.AuditLogs.IgnoreQueryFilters()
            .Where(a => a.Entity == nameof(EmployeeBiometricIdAssignment)).ToListAsync();
        Assert.Contains(audits, a => a.RecordKey == assignment.Id.ToString() && a.Action == "Added" &&
            a.CompanyId == Company.DefaultId);

        var page = await service.DirectoryAsync(new EmployeeDirectoryQuery { Search = "000123" }, true, default);
        Assert.Equal("000123", Assert.Single(page.Items, e => e.Id == created.Id).BiometricsId);
        var substring = await service.DirectoryAsync(new EmployeeDirectoryQuery { Search = "123" }, true, default);
        Assert.Contains(substring.Items, e => e.Id == created.Id);
    }

    [Fact]
    public async Task BiometricIdRejectsDuplicatesHistoricalReuseAndIsAppendOnly()
    {
        var (db, options, _, service) = await CreateOrganizationAsync();
        await using var _ = db;
        var owner = await service.SaveAsync(null, EmployeeInput("BIO-010", "000777"), default);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, EmployeeInput("BIO-011", "000777"), default));
        var other = await service.SaveAsync(null, EmployeeInput("BIO-012"), default);
        var rejected = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(other.Id, EmployeeInput("BIO-012", "000777", rowVersion: other.RowVersion), default));
        Assert.Equal("An employee with this biometrics ID already exists.", rejected.Message);
        Assert.Null((await service.GetAsync(other.Id, true, default)).BiometricsId);

        // Clearing an ID keeps its historical ownership, and the same employee can reclaim it once.
        var cleared = await service.SaveAsync(owner.Id,
            EmployeeInput("BIO-010", null, rowVersion: owner.RowVersion), default);
        Assert.Null(cleared.BiometricsId);
        var reclaim = await service.SaveAsync(owner.Id,
            EmployeeInput("BIO-010", "000777", rowVersion: cleared.RowVersion), default);
        Assert.Equal("000777", reclaim.BiometricsId);
        Assert.Equal(1, await db.EmployeeBiometricIdAssignments.IgnoreQueryFilters()
            .CountAsync(a => a.EmployeeId == owner.Id && a.BiometricsId == "000777"));
        cleared = await service.SaveAsync(owner.Id,
            EmployeeInput("BIO-010", null, rowVersion: reclaim.RowVersion), default);

        var historical = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, EmployeeInput("BIO-013", "000777"), default));
        Assert.Contains("previously assigned", historical.Message);
        var historicalUpdate = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(other.Id, EmployeeInput("BIO-012", "000777", rowVersion: other.RowVersion), default));
        Assert.Contains("previously assigned", historicalUpdate.Message);
        Assert.Null((await service.GetAsync(other.Id, true, default)).BiometricsId);

        // Registry rows are append-only even in setup scope.
        await using var tamper = new OrganizationDbContext(options);
        var row = await tamper.EmployeeBiometricIdAssignments.IgnoreQueryFilters()
            .SingleAsync(a => a.EmployeeId == owner.Id);
        row.BiometricsId = "999999";
        await Assert.ThrowsAsync<InvalidOperationException>(() => tamper.SaveChangesAsync());
        tamper.ChangeTracker.Clear();
        var toDelete = await tamper.EmployeeBiometricIdAssignments.IgnoreQueryFilters()
            .SingleAsync(a => a.EmployeeId == owner.Id);
        tamper.EmployeeBiometricIdAssignments.Remove(toDelete);
        await Assert.ThrowsAsync<InvalidOperationException>(() => tamper.SaveChangesAsync());
    }

    [Fact]
    public async Task BiometricIdUniquenessIsCompanyScoped()
    {
        var database = Guid.NewGuid().ToString();
        var (db, options, _, service) = await CreateOrganizationAsync(database);
        await using var _ = db;
        var defaultEmployee = await service.SaveAsync(null, EmployeeInput("BIO-SCOPE-1", "000555"), default);
        Assert.Equal("000555", defaultEmployee.BiometricsId);

        var company = new Company { Id = Guid.NewGuid(), Code = "B", LegalName = "Company B", DisplayName = "B" };
        company.Validate();
        var department = new Department { CompanyId = company.Id, Code = "OPS", Name = "B Operations" };
        department.Validate();
        var position = new Position { CompanyId = company.Id, Code = "STAFF", Title = "Staff", IsActive = true };
        position.Validate();
        var type = new EmploymentType { CompanyId = company.Id, Code = "REG", Name = "Regular", IsActive = true };
        type.Validate();
        var status = new EmploymentStatus
        {
            CompanyId = company.Id, Code = "ACTIVE", Name = "Active", IsActive = true, AllowsAccess = true
        };
        status.Validate();
        await using (var seed = new OrganizationDbContext(options))
        {
            using var setup = seed.BeginSetupScope();
            seed.Companies.Add(company);
            seed.Departments.Add(department);
            seed.Positions.Add(position);
            seed.EmploymentTypes.Add(type);
            seed.EmploymentStatuses.Add(status);
            seed.DepartmentPositions.Add(new DepartmentPosition
            {
                CompanyId = company.Id,
                DepartmentId = department.Id,
                PositionId = position.Id,
                IsActive = true
            });
            await seed.SaveChangesAsync();
        }

        await using var companyBDb = new OrganizationDbContext(options, null, new FixedCompanyContext(company.Id));
        var companyBService = new EmployeeService(new OrganizationRepository(companyBDb));
        var companyBEmployee = await companyBService.SaveAsync(null,
            EmployeeInput("BIO-B-1", "000555", department.Id, position.Id, type.Id, status.Id), default);
        Assert.Equal("000555", companyBEmployee.BiometricsId);
        Assert.Equal(company.Id, companyBEmployee.CompanyId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => companyBService.SaveAsync(null,
            EmployeeInput("BIO-B-2", "000555", department.Id, position.Id, type.Id, status.Id), default));
        Assert.Equal("000555", (await service.GetAsync(defaultEmployee.Id, true, default)).BiometricsId);
    }

    [Fact]
    public async Task SampleBiometricAssignmentSkipsAdminPreservesExistingIdsAndAvoidsHistoricalOwnership()
    {
        var (db, _, _, service) = await CreateOrganizationAsync();
        await using var _ = db;
        var employee = await service.SaveAsync(null, EmployeeInput("BIO-NEW", null), default);
        var existing = await service.SaveAsync(null, EmployeeInput("BIO-KEEP", "000123"), default);
        var reserved = $"SIM-{employee.Id:N}";
        var previous = await service.SaveAsync(null, EmployeeInput("BIO-OLD", reserved), default);
        (await db.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == previous.Id)).BiometricsId = null;
        await db.SaveChangesAsync();

        var ids = new[] { OrganizationSeeder.DefaultEmployeeId, employee.Id, existing.Id };
        var seeder = new OrganizationSeeder(db);
        var result = await seeder.EnsureSampleBiometricIdsAsync(Company.DefaultId, ids);
        Assert.DoesNotContain(OrganizationSeeder.DefaultEmployeeId, result.Keys);
        Assert.Null((await db.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == OrganizationSeeder.DefaultEmployeeId)).BiometricsId);
        Assert.Equal("000123", result[existing.Id]);
        Assert.Equal(reserved + "-1", result[employee.Id]);
        Assert.Equal(result.OrderBy(item => item.Key), (await seeder.EnsureSampleBiometricIdsAsync(Company.DefaultId, ids)).OrderBy(item => item.Key));
        Assert.Equal(3, await db.EmployeeBiometricIdAssignments.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task ImportMatchesWithinCompanyNormalizesUtcAndPreservesHistoricalMapping()
    {
        var (org, _, _, service) = await CreateOrganizationAsync();
        await using var _ = org;
        var employee = await service.SaveAsync(null, EmployeeInput("ATT-001", "000001"), default);
        var clock = new TestClock(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        await using var tk = CreateTimekeepingDb();
        var import = CreateImport(org, tk, clock);

        var batch = new RawAttendanceSourceBatch("ZKBioTime", "device-1", "Asia/Manila",
        [
            new RawAttendanceSourceRecord(10, " 000001 ", new DateTime(2026, 12, 28, 7, 55, 0), "0", "1", "0",
                "SN-1", "Terminal 1", "Main Gate", new DateTime(2026, 12, 28, 7, 56, 0), "TX-001"),
            new RawAttendanceSourceRecord(11, "999999", new DateTime(2026, 12, 28, 8, 5, 0), "0", "2", null,
                null, null, null, null, "TX-002")
        ]);
        Assert.Equal(new RawAttendanceImportResult(2, 0, 1, 1),
            await import.ImportBatchAsync(Company.DefaultId, batch, default));

        var rows = await tk.RawAttendanceTransactions.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(2, rows.Count);
        var matched = rows.Single(x => x.SourceTransactionId == "TX-001");
        Assert.Equal(employee.Id, matched.EmployeeId);
        Assert.Equal("000001", matched.EmpCode);
        Assert.Equal(new DateTime(2026, 12, 28, 7, 55, 0), matched.PunchTime);
        Assert.Equal(DateTimeKind.Unspecified, matched.PunchTime.Kind);
        Assert.Equal(new DateTime(2026, 12, 27, 23, 55, 0), matched.PunchTimeUtc);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, matched.ImportedAtUtc);
        Assert.Equal("ZKBioTime", matched.SourceSystem);
        Assert.Equal("device-1", matched.SourceInstance);
        Assert.Equal("Asia/Manila", matched.SourceTimeZoneId);
        Assert.Equal(10, matched.SourceRecordId);
        Assert.Equal("Terminal 1", matched.TerminalAlias);
        Assert.Equal("Main Gate", matched.AreaAlias);
        Assert.Null(rows.Single(x => x.SourceTransactionId == "TX-002").EmployeeId);

        Assert.Equal(new RawAttendanceImportResult(0, 2, 0, 0),
            await import.ImportBatchAsync(Company.DefaultId, batch, default));
        Assert.Equal(2, await tk.RawAttendanceTransactions.CountAsync());

        // Historical mapping survives biometric ID changes; new punches for the old code stay unresolved.
        var tracked = await org.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == employee.Id);
        tracked.BiometricsId = "000002";
        await org.SaveChangesAsync();
        var later = new RawAttendanceSourceBatch("ZKBioTime", "device-1", "Asia/Manila",
        [
            new RawAttendanceSourceRecord(12, "000001", new DateTime(2026, 12, 29, 8, 0, 0), "0", "1", null,
                null, null, null, null, "TX-003"),
            new RawAttendanceSourceRecord(13, "000002", new DateTime(2026, 12, 29, 9, 0, 0), "0", "1", null,
                null, null, null, null, "TX-004")
        ]);
        Assert.Equal(new RawAttendanceImportResult(2, 0, 1, 1),
            await import.ImportBatchAsync(Company.DefaultId, later, default));
        var after = await tk.RawAttendanceTransactions.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(employee.Id, after.Single(x => x.SourceTransactionId == "TX-001").EmployeeId);
        Assert.Null(after.Single(x => x.SourceTransactionId == "TX-003").EmployeeId);
        Assert.Equal(employee.Id, after.Single(x => x.SourceTransactionId == "TX-004").EmployeeId);

        var localResult = await import.ImportAsync(Company.DefaultId, default);
        Assert.Equal(4, localResult.Skipped);
        Assert.Equal(0, localResult.Imported);
    }

    [Fact]
    public async Task ImportIsIdempotentBySourceIdentityAndRawTransactionsAreImmutable()
    {
        var (org, _, _, _) = await CreateOrganizationAsync();
        await using var _ = org;
        var clock = new TestClock(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        await using var tk = CreateTimekeepingDb();
        var import = CreateImport(org, tk, clock);

        var batch = new RawAttendanceSourceBatch("ZKBioTime", "device-1", "UTC",
        [
            new RawAttendanceSourceRecord(1, "UNKNOWN", new DateTime(2026, 12, 28, 8, 0, 0), "0", null, null,
                null, null, null, null, "DUP"),
            new RawAttendanceSourceRecord(2, "UNKNOWN", new DateTime(2026, 12, 28, 8, 1, 0), "0", null, null,
                null, null, null, null, "DUP"),
            new RawAttendanceSourceRecord(3, "UNKNOWN", new DateTime(2026, 12, 28, 8, 2, 0), "0", null, null,
                null, null, null, null, "UNIQUE")
        ]);
        Assert.Equal(new RawAttendanceImportResult(2, 1, 0, 2),
            await import.ImportBatchAsync(Company.DefaultId, batch, default));
        Assert.Equal(new DateTime(2026, 12, 28, 8, 0, 0),
            (await tk.RawAttendanceTransactions.SingleAsync(x => x.SourceTransactionId == "DUP")).PunchTimeUtc);

        var otherInstance = new RawAttendanceSourceBatch("ZKBioTime", "device-2", "UTC",
        [
            new RawAttendanceSourceRecord(4, "UNKNOWN", new DateTime(2026, 12, 28, 8, 0, 0), "0", null, null,
                null, null, null, null, "DUP")
        ]);
        Assert.Equal(new RawAttendanceImportResult(1, 0, 0, 1),
            await import.ImportBatchAsync(Company.DefaultId, otherInstance, default));
        Assert.Equal(new RawAttendanceImportResult(0, 3, 0, 0),
            await import.ImportBatchAsync(Company.DefaultId, batch, default));
        Assert.Equal(3, await tk.RawAttendanceTransactions.IgnoreQueryFilters().CountAsync());

        await Assert.ThrowsAsync<ArgumentException>(() => import.ImportBatchAsync(Company.DefaultId,
            new RawAttendanceSourceBatch("ZKBioTime", "device-1", "Invalid/Zone", []), default));

        var stored = await tk.RawAttendanceTransactions
            .SingleAsync(x => x.SourceTransactionId == "DUP" && x.SourceInstance == "device-1");
        stored.PunchState = "1";
        await Assert.ThrowsAsync<InvalidOperationException>(() => tk.SaveChangesAsync());
        tk.ChangeTracker.Clear();
        var toDelete = await tk.RawAttendanceTransactions.SingleAsync(x => x.SourceTransactionId == "UNIQUE");
        tk.RawAttendanceTransactions.Remove(toDelete);
        await Assert.ThrowsAsync<InvalidOperationException>(() => tk.SaveChangesAsync());
        tk.ChangeTracker.Clear();
        var persisted = await tk.RawAttendanceTransactions
            .SingleAsync(x => x.SourceTransactionId == "DUP" && x.SourceInstance == "device-1");
        Assert.Equal("0", persisted.PunchState);
        Assert.Equal(3, await tk.RawAttendanceTransactions.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task SimulationSeederUsesPublishedOvernightBoundsAndIsIdempotent()
    {
        var (org, _, _, employees) = await CreateOrganizationAsync();
        await using var _ = org;
        var employee = await employees.SaveAsync(null, EmployeeInput("BIO-SIM", "000123"), default);
        var clock = new TestClock(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        await using var tk = CreateTimekeepingDb();
        var seeder = new SimulationAttendanceSeeder(CreateImport(org, tk, clock));
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
        var start = new DateTimeOffset(2026, 12, 16, 22, 0, 0, TimeSpan.FromHours(8));
        var workdays = new[] { new SimulatedWorkday(employee.Id, "000123", new(2026, 12, 16), start, start.AddHours(8)) };

        Assert.Equal(new RawAttendanceImportResult(2, 0, 2, 0), await seeder.SeedAsync(Company.DefaultId, zone, workdays));
        var rows = await tk.RawAttendanceTransactions.IgnoreQueryFilters().OrderBy(x => x.PunchTime).ToArrayAsync();
        Assert.Equal(new[] { "0", "1" }, rows.Select(row => row.PunchState));
        Assert.Equal(new[] { 16, 17 }, rows.Select(row => row.PunchTime.Day));
        Assert.All(rows, row =>
        {
            Assert.Equal(Company.DefaultId, row.CompanyId);
            Assert.Equal(employee.Id, row.EmployeeId);
            Assert.Equal("000123", row.EmpCode);
            Assert.Equal("Simulation", row.SourceSystem);
            Assert.Equal("sample-december-2026", row.SourceInstance);
            Assert.Equal(zone.Id, row.SourceTimeZoneId);
            Assert.Equal(TimeZoneInfo.ConvertTimeToUtc(row.PunchTime, zone), row.PunchTimeUtc);
            Assert.Equal(clock.GetUtcNow().UtcDateTime, row.ImportedAtUtc);
        });
        Assert.Equal(new RawAttendanceImportResult(0, 2, 0, 0), await seeder.SeedAsync(Company.DefaultId, zone, workdays));
        Assert.Equal(2, await tk.RawAttendanceTransactions.IgnoreQueryFilters().CountAsync());
    }

    private static RawAttendanceSourceBatch December28Fixture(string code) => new("Simulation", "local-simulation", "Asia/Manila",
    [
        new(1, code, new DateTime(2026, 12, 28, 7, 55, 0), "0", "1", "0", "SIM", "Simulation Terminal", null, null, "SIM-20261228-0001"),
        new(2, code, new DateTime(2026, 12, 28, 17, 5, 0), "1", "1", "0", "SIM", "Simulation Terminal", null, null, "SIM-20261228-0002")
    ]);

    [Fact, Trait("Category", "SqlServer")]
    public async Task SqlServerBiometricsSummaryUsesTheFilteredSetBeforePaging()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_Biometrics_"
            + Guid.NewGuid().ToString("N");
        await using var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseSqlServer(connection).Options);
        await using var timekeeping = new TimekeepingDbContext(new DbContextOptionsBuilder<TimekeepingDbContext>()
            .UseSqlServer(connection).Options);
        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await timekeeping.Database.MigrateAsync();
            var employees = new EmployeeService(new OrganizationRepository(organization));
            var employee = await employees.SaveAsync(null, EmployeeInput("BIOMETRICS-SQL", "000001",
                departmentId: OrganizationSeeder.AdminDepartmentId, positionId: OrganizationSeeder.ManagerPositionId), default);
            var import = CreateImport(organization, timekeeping, TimeProvider.System);
            var real = December28Fixture("000001") with { SourceSystem = "ZKBioTime", SourceInstance = "test-device" };
            Assert.Equal(2, (await import.ImportBatchAsync(Company.DefaultId, real, default)).Imported);
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
            var start = new DateTimeOffset(2026, 12, 16, 22, 0, 0, TimeSpan.FromHours(8));
            var sample = new[] { new SimulatedWorkday(employee.Id, "000001", new(2026, 12, 16), start, start.AddHours(8)) };
            var seeder = new SimulationAttendanceSeeder(import);
            Assert.Equal(2, (await seeder.SeedAsync(Company.DefaultId, zone, sample)).Imported);
            Assert.Equal(2, (await seeder.SeedAsync(Company.DefaultId, zone, sample)).Skipped);
            var service = new RawAttendanceService(new FixedAccess(Company.DefaultId), new FixedScopeResolver(EmployeeReadScope.Global),
                new TimekeepingOrganizationDirectory(organization), new RawAttendanceRepository(timekeeping));
            var first = await service.ListAsync(new RawAttendanceQuery
            {
                DataSource = RawDataSource.Sample, Mapping = RawMapping.Matched, PageSize = 1, Sort = RawAttendanceSort.Oldest,
                DepartmentId = OrganizationSeeder.AdminDepartmentId, Device = "SIM-TERMINAL-01", Search = "BIOMETRICS-SQL"
            }, default);
            Assert.Equal(2, first.Total);
            Assert.Equal(new RawAttendanceSummary(1, 1, 0), first.Summary);
            Assert.Equal("0", Assert.Single(first.Items).PunchState);
            Assert.Equal(employee.Id, first.Items[0].EmployeeId);
            var realLogs = await service.ListAsync(new RawAttendanceQuery { DataSource = RawDataSource.Real }, default);
            Assert.Equal(2, realLogs.Total);
            Assert.All(realLogs.Items, row => Assert.Equal(new DateOnly(2026, 12, 28), DateOnly.FromDateTime(row.PunchTime)));
        }
        finally
        {
            await organization.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ReadServiceEnforcesScopeFiltersPaginationAndCompanyIsolation()
    {
        var (org, _, _, employeeService) = await CreateOrganizationAsync();
        await using var _ = org;
        var manager = await employeeService.SaveAsync(null,
            EmployeeInput("READ-M", "000100", firstName: "Mina", lastName: "Manager"), default);
        var report = await employeeService.SaveAsync(null,
            EmployeeInput("READ-R", "000101", reportsTo: manager.Id, firstName: "Rico", lastName: "Report"), default);
        var peer = await employeeService.SaveAsync(null,
            EmployeeInput("READ-P", "000102", firstName: "Pia", lastName: "Peer"), default);
        var other = await employeeService.SaveAsync(null,
            EmployeeInput("READ-O", "000103", departmentId: OrganizationSeeder.AdminDepartmentId,
                positionId: OrganizationSeeder.HrOfficerPositionId, firstName: "Oscar", lastName: "Other"), default);

        var clock = new TestClock(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        await using var tk = CreateTimekeepingDb();
        var import = CreateImport(org, tk, clock);
        Assert.Equal(new RawAttendanceImportResult(2, 0, 2, 0),
            await import.ImportBatchAsync(Company.DefaultId, December28Fixture("000100"), default));
        var zkBatch = new RawAttendanceSourceBatch("ZKBioTime", "zk-local", "Asia/Manila",
        [
            new RawAttendanceSourceRecord(21, "000100", new DateTime(2026, 12, 29, 8, 0, 0), "0", "1", "0",
                "ZK-1", "ZK Terminal", "Lobby", null, "ZK-1"),
            new RawAttendanceSourceRecord(22, "000101", new DateTime(2026, 12, 28, 9, 0, 0), "0", "1", "0",
                "ZK-1", "ZK Terminal", "Lobby", null, "ZK-2"),
            new RawAttendanceSourceRecord(23, "000102", new DateTime(2026, 12, 28, 10, 0, 0), "0", "1", "0",
                "ZK-1", "ZK Terminal", "Lobby", null, "ZK-3"),
            new RawAttendanceSourceRecord(24, "000103", new DateTime(2026, 12, 28, 11, 0, 0), "0", "1", "0",
                "ZK-1", "ZK Terminal", "Lobby", null, "ZK-4"),
            new RawAttendanceSourceRecord(25, "999999", new DateTime(2026, 12, 28, 12, 0, 0), "0", "1", "0",
                "ZK-1", "ZK Terminal", "Lobby", null, "ZK-5")
        ]);
        Assert.Equal(new RawAttendanceImportResult(5, 0, 4, 1),
            await import.ImportBatchAsync(Company.DefaultId, zkBatch, default));

        var (companyB, companyBEmployee) = await AddSecondCompanyEmployeeAsync(org, "000100", "B-EMP-1");
        Assert.Equal(new RawAttendanceImportResult(2, 0, 1, 1),
            await import.ImportBatchAsync(companyB.Id, new RawAttendanceSourceBatch("ZKBioTime", "zk-local",
                "Asia/Manila",
                [
                    new RawAttendanceSourceRecord(31, "000100", new DateTime(2026, 12, 28, 13, 0, 0), "0", "1",
                        "0", "ZK-B", "B Terminal", "B Lobby", null, "B-1"),
                    new RawAttendanceSourceRecord(32, "000102", new DateTime(2026, 12, 28, 13, 5, 0), "0", "1",
                        "0", "ZK-B", "B Terminal", "B Lobby", null, "B-2")
                ]), default));

        var directory = new TimekeepingOrganizationDirectory(org);
        var repository = new RawAttendanceRepository(tk);
        RawAttendanceService ServiceFor(EmployeeReadScope scope, Guid? company = null) => new(
            new FixedAccess(company ?? Company.DefaultId), new FixedScopeResolver(scope), directory, repository);

        var global = ServiceFor(EmployeeReadScope.Global);
        var all = await global.ListAsync(new RawAttendanceQuery { PageSize = 50 }, default);
        Assert.Equal(7, all.Total);
        Assert.Equal(new[]
        {
            "ZK-1", "SIM-20261228-0002", "ZK-5", "ZK-4", "ZK-3", "ZK-2",
            "SIM-20261228-0001"
        }, all.Items.Select(x => x.SourceTransactionId).ToArray());
        Assert.All(all.Items, item => Assert.Equal(Company.DefaultId, item.CompanyId));

        var simulated = all.Items.Single(x => x.SourceTransactionId == "SIM-20261228-0002");
        Assert.True(simulated.IsSimulated);
        Assert.Equal(manager.Id, simulated.EmployeeId);
        Assert.Equal("READ-M", simulated.EmployeeNumber);
        Assert.Equal("Mina Manager", simulated.EmployeeName);
        Assert.Equal("000100", simulated.BiometricId);
        Assert.Equal("Simulation Terminal", simulated.TerminalAlias);
        var normal = all.Items.Single(x => x.SourceTransactionId == "ZK-2");
        Assert.False(normal.IsSimulated);
        Assert.Equal(report.Id, normal.EmployeeId);
        Assert.Equal("Rico Report", normal.EmployeeName);
        Assert.Equal("ZK Terminal", normal.TerminalAlias);
        var unmatched = all.Items.Single(x => x.SourceTransactionId == "ZK-5");
        Assert.Null(unmatched.EmployeeId);
        Assert.Null(unmatched.EmployeeNumber);
        Assert.Null(unmatched.EmployeeName);
        Assert.Equal("999999", unmatched.BiometricId);

        var oneDay = await global.ListAsync(new RawAttendanceQuery
        {
            FromDate = new DateOnly(2026, 12, 28), ToDate = new DateOnly(2026, 12, 28)
        }, default);
        Assert.Equal(6, oneDay.Total);
        var filtered = await global.ListAsync(new RawAttendanceQuery { EmployeeId = manager.Id }, default);
        Assert.Equal(3, filtered.Total);
        Assert.All(filtered.Items, item => Assert.Equal(manager.Id, item.EmployeeId));
        await Assert.ThrowsAsync<ArgumentException>(() => global.ListAsync(new RawAttendanceQuery
        {
            FromDate = new DateOnly(2026, 12, 29), ToDate = new DateOnly(2026, 12, 28)
        }, default));
        var page1 = await global.ListAsync(new RawAttendanceQuery { Page = 1, PageSize = 2 }, default);
        Assert.Equal(7, page1.Total);
        Assert.Equal(new[] { "ZK-1", "SIM-20261228-0002" },
            page1.Items.Select(x => x.SourceTransactionId).ToArray());
        var page4 = await global.ListAsync(new RawAttendanceQuery { Page = 4, PageSize = 2 }, default);
        Assert.Equal("SIM-20261228-0001", Assert.Single(page4.Items).SourceTransactionId);

        var options = await global.OptionsAsync(default);
        Assert.Equal("Asia/Manila", options.TimeZoneId);
        Assert.Equal(5, options.Employees.Length);
        var managerOption = options.Employees.Single(x => x.Id == manager.Id);
        Assert.Equal("READ-M", managerOption.EmployeeNumber);
        Assert.Equal("Mina Manager", managerOption.Name);
        Assert.Equal("000100", managerOption.BiometricsId);
        Assert.DoesNotContain(options.Employees, x => x.Id == companyBEmployee.Id);

        var team = ServiceFor(new EmployeeReadScope(false, manager.Id, false, true, []));
        var teamPage = await team.ListAsync(new RawAttendanceQuery(), default);
        Assert.Equal(4, teamPage.Total);
        Assert.All(teamPage.Items, item => Assert.Contains(item.EmployeeId, new Guid?[] { manager.Id, report.Id }));
        Assert.Equal(2, (await team.OptionsAsync(default)).Employees.Length);
        var hidden = await team.ListAsync(new RawAttendanceQuery { EmployeeId = peer.Id }, default);
        Assert.Equal(0, hidden.Total);
        Assert.Empty(hidden.Items);
        var visible = await team.ListAsync(new RawAttendanceQuery { EmployeeId = report.Id }, default);
        Assert.Equal("ZK-2", Assert.Single(visible.Items).SourceTransactionId);

        var own = ServiceFor(new EmployeeReadScope(false, report.Id, true, false, []));
        var ownPage = await own.ListAsync(new RawAttendanceQuery(), default);
        Assert.Equal("ZK-2", Assert.Single(ownPage.Items).SourceTransactionId);
        Assert.Equal(report.Id, Assert.Single((await own.OptionsAsync(default)).Employees).Id);

        var department = ServiceFor(new EmployeeReadScope(false, null, false, false,
            [OrganizationSeeder.HrDepartmentId]));
        var departmentPage = await department.ListAsync(new RawAttendanceQuery(), default);
        Assert.Equal(5, departmentPage.Total);
        Assert.All(departmentPage.Items,
            item => Assert.Contains(item.EmployeeId, new Guid?[] { manager.Id, report.Id, peer.Id }));
        Assert.Equal(3, (await department.OptionsAsync(default)).Employees.Length);

        var none = ServiceFor(EmployeeReadScope.None);
        Assert.Equal(0, (await none.ListAsync(new RawAttendanceQuery(), default)).Total);
        Assert.Empty((await none.OptionsAsync(default)).Employees);

        var companyBService = ServiceFor(EmployeeReadScope.Global, companyB.Id);
        var companyBPage = await companyBService.ListAsync(new RawAttendanceQuery(), default);
        Assert.Equal(2, companyBPage.Total);
        Assert.All(companyBPage.Items, item => Assert.Equal(companyB.Id, item.CompanyId));
        var companyBMatched = companyBPage.Items.Single(x => x.SourceTransactionId == "B-1");
        Assert.Equal(companyBEmployee.Id, companyBMatched.EmployeeId);
        Assert.Equal("B-EMP-1", companyBMatched.EmployeeNumber);
        Assert.Null(companyBPage.Items.Single(x => x.SourceTransactionId == "B-2").EmployeeId);
    }
}
