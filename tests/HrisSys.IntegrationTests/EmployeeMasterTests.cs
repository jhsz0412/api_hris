using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeMasterTests
{
    private const string MainOfficeId = "566f4400-022d-407a-b907-000000000040";
    private const string ResignationReasonId = "566f4400-022d-407a-b907-000000000050";

    private static readonly Guid MainOfficeGuid = new(MainOfficeId);
    private static readonly Guid ResignationReasonGuid = new(ResignationReasonId);

    private static async Task<(OrganizationDbContext Db, OrganizationRepository Repository, EmployeeService Service)>
        CreateAsync()
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new OrganizationSeeder(db).SeedAsync();
        var repository = new OrganizationRepository(db);
        return (db, repository, new EmployeeService(repository));
    }

    private static EmployeeRequest Input(
        string number,
        Guid? departmentId = null,
        Guid? positionId = null,
        Guid? employmentTypeId = null,
        Guid? employmentStatusId = null,
        string? firstName = null,
        string? middleName = null,
        string? lastName = null,
        string? nameSuffix = null,
        string? preferredName = null,
        DateOnly? dateOfBirth = null,
        string? sexCode = null,
        string? civilStatusCode = null,
        string? nationalityCode = null,
        string? workEmail = null,
        string? workPhone = null,
        string? workPhoneExtension = null,
        string? profilePhoto = null,
        Guid? reportsToEmployeeId = null,
        Guid? workLocationId = null,
        DateOnly? originalHireDate = null,
        DateOnly? currentEmploymentStartDate = null,
        DateOnly? regularizationDate = null,
        DateOnly? separationDate = null,
        Guid? separationReasonId = null,
        byte[]? rowVersion = null) => new()
    {
        EmployeeNumber = number,
        FirstName = firstName ?? "Test",
        MiddleName = middleName,
        LastName = lastName ?? "Employee",
        NameSuffix = nameSuffix,
        PreferredName = preferredName,
        DateOfBirth = dateOfBirth,
        SexCode = sexCode,
        CivilStatusCode = civilStatusCode,
        NationalityCode = nationalityCode,
        WorkEmail = workEmail,
        WorkPhone = workPhone,
        WorkPhoneExtension = workPhoneExtension,
        ProfilePhoto = profilePhoto,
        DepartmentId = departmentId ?? OrganizationSeeder.HrDepartmentId,
        PositionId = positionId ?? OrganizationSeeder.HrOfficerPositionId,
        ReportsToEmployeeId = reportsToEmployeeId,
        WorkLocationId = workLocationId,
        EmploymentTypeId = employmentTypeId ?? OrganizationSeeder.PermanentTypeId,
        EmploymentStatusId = employmentStatusId ?? OrganizationSeeder.ActiveStatusId,
        OriginalHireDate = originalHireDate ?? new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = currentEmploymentStartDate ?? new DateOnly(2020, 1, 1),
        RegularizationDate = regularizationDate,
        SeparationDate = separationDate,
        SeparationReasonId = separationReasonId,
        RowVersion = rowVersion
    };

    private sealed class FixedScopeResolver(EmployeeReadScope scope) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Scope { get; set; } = scope;
        public EmployeeReadScope Resolve(string permission = "employees.read") => Scope;
    }

    [Fact]
    public async Task MasterFieldsProfilePhotoRelatedNamesAuditAndPrivateFieldsWork()
    {
        var (db, _, service) = await CreateAsync();
        await using var _ = db;

        var manager = await service.SaveAsync(null, Input("MGR-01", firstName: "Maria", lastName: "Santos",
            profilePhoto: "  https://cdn.example.com/maria.png  ", workLocationId: MainOfficeGuid), default);
        Assert.Equal("https://cdn.example.com/maria.png", manager.ProfilePhoto);
        Assert.Equal("Human Resources", manager.DepartmentName);
        Assert.Equal("HR Officer", manager.PositionName);
        Assert.Null(manager.SupervisorName);
        Assert.Equal("Main Office", manager.WorkLocationName);
        Assert.Equal("Permanent", manager.EmploymentTypeName);
        Assert.Equal("Active", manager.EmploymentStatusName);
        Assert.NotEqual(default, manager.CreatedAtUtc);
        Assert.Null(manager.UpdatedAtUtc);
        Assert.Null(manager.ArchivedAtUtc);

        var created = await service.SaveAsync(null, Input("EMP-01",
            firstName: "Juan", middleName: "Dela", lastName: "Cruz", nameSuffix: "Jr.",
            preferredName: "Johnny", dateOfBirth: new DateOnly(1990, 5, 6),
            sexCode: "M", civilStatusCode: "S", nationalityCode: "PHL",
            workEmail: "juan@example.com", workPhone: "123", workPhoneExtension: "45",
            profilePhoto: "  /photos/juan.png  ",
            reportsToEmployeeId: manager.Id, workLocationId: MainOfficeGuid,
            originalHireDate: new DateOnly(2021, 1, 1),
            currentEmploymentStartDate: new DateOnly(2021, 2, 1),
            regularizationDate: new DateOnly(2021, 8, 1)), default);

        Assert.Equal("EMP-01", created.EmployeeNumber);
        Assert.Equal("Juan", created.FirstName);
        Assert.Equal("Dela", created.MiddleName);
        Assert.Equal("Cruz", created.LastName);
        Assert.Equal("Jr.", created.NameSuffix);
        Assert.Equal("Johnny", created.PreferredName);
        Assert.Equal(new DateOnly(1990, 5, 6), created.DateOfBirth);
        Assert.Equal("M", created.SexCode);
        Assert.Equal("S", created.CivilStatusCode);
        Assert.Equal("PHL", created.NationalityCode);
        Assert.Equal("juan@example.com", created.WorkEmail);
        Assert.Equal("123", created.WorkPhone);
        Assert.Equal("45", created.WorkPhoneExtension);
        Assert.Equal("/photos/juan.png", created.ProfilePhoto);
        Assert.Equal("Human Resources", created.DepartmentName);
        Assert.Equal("HR Officer", created.PositionName);
        Assert.Equal("Maria Santos", created.SupervisorName);
        Assert.Equal("Main Office", created.WorkLocationName);
        Assert.Null(created.SeparationReasonName);
        Assert.Equal("Permanent", created.EmploymentTypeName);
        Assert.Equal("Active", created.EmploymentStatusName);
        Assert.NotEqual(default, created.CreatedAtUtc);
        Assert.Null(created.UpdatedAtUtc);

        var updated = await service.SaveAsync(created.Id, Input("EMP-01",
            firstName: "Juan", middleName: "Dela", lastName: "Cruz", nameSuffix: "Jr.",
            preferredName: "John", dateOfBirth: new DateOnly(1990, 5, 6),
            sexCode: "M", civilStatusCode: "S", nationalityCode: "PHL",
            workEmail: "juan@example.com", workPhone: "123", workPhoneExtension: "45",
            profilePhoto: "  /photos/juan-new.png  ",
            reportsToEmployeeId: manager.Id, workLocationId: MainOfficeGuid,
            employmentStatusId: OrganizationSeeder.ResignedStatusId,
            originalHireDate: new DateOnly(2021, 1, 1),
            currentEmploymentStartDate: new DateOnly(2021, 2, 1),
            regularizationDate: new DateOnly(2021, 8, 1),
            separationDate: new DateOnly(2023, 3, 1), separationReasonId: ResignationReasonGuid,
            rowVersion: created.RowVersion), default);

        Assert.Equal("John", updated.PreferredName);
        Assert.Equal("/photos/juan-new.png", updated.ProfilePhoto);
        Assert.Equal("Resigned", updated.EmploymentStatusName);
        Assert.Equal("Resignation", updated.SeparationReasonName);
        Assert.Equal(new DateOnly(2023, 3, 1), updated.SeparationDate);
        Assert.NotEqual(default, updated.CreatedAtUtc);
        Assert.NotNull(updated.UpdatedAtUtc);

        var publicDetail = await service.GetAsync(updated.Id, false, default);
        Assert.Null(publicDetail.DateOfBirth);
        Assert.Null(publicDetail.SexCode);
        Assert.Null(publicDetail.CivilStatusCode);
        Assert.Null(publicDetail.NationalityCode);
        Assert.Equal("/photos/juan-new.png", publicDetail.ProfilePhoto);
        Assert.Equal("juan@example.com", publicDetail.WorkEmail);
        Assert.Equal("Maria Santos", publicDetail.SupervisorName);

        var privateDetail = await service.GetAsync(updated.Id, true, default);
        Assert.Equal(new DateOnly(1990, 5, 6), privateDetail.DateOfBirth);
        Assert.Equal("M", privateDetail.SexCode);
        Assert.Equal("S", privateDetail.CivilStatusCode);
        Assert.Equal("PHL", privateDetail.NationalityCode);

        var publicList = (await service.ListAsync(false, false, default)).Single(e => e.Id == updated.Id);
        Assert.Null(publicList.DateOfBirth);
        Assert.Equal("/photos/juan-new.png", publicList.ProfilePhoto);
        var privateList = (await service.ListAsync(false, true, default)).Single(e => e.Id == updated.Id);
        Assert.Equal(new DateOnly(1990, 5, 6), privateList.DateOfBirth);

        var page = await service.DirectoryAsync(new EmployeeDirectoryQuery { Search = "EMP-01" }, false, default);
        var row = Assert.Single(page.Items);
        Assert.Null(row.DateOfBirth);
        Assert.Equal("/photos/juan-new.png", row.ProfilePhoto);
        Assert.Equal("Maria Santos", row.SupervisorName);
    }

    [Fact]
    public async Task RejectsDuplicateNumbersInvalidValuesReferencesAndSupervisorCycles()
    {
        var (db, repository, service) = await CreateAsync();
        await using var _ = db;

        var first = await service.SaveAsync(null, Input("  dup-01  "), default);
        Assert.Equal("dup-01", first.EmployeeNumber);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, Input("DUP-01"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, Input("  Dup-01  "), default));

        var second = await service.SaveAsync(null, Input("EMP-02"), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(second.Id, Input("dup-01", rowVersion: second.RowVersion), default));
        var unchanged = await service.GetAsync(second.Id, true, default);
        Assert.Equal("EMP-02", unchanged.EmployeeNumber);

        var sameNumber = await service.SaveAsync(first.Id,
            Input(" DUP-01 ", rowVersion: first.RowVersion), default);
        Assert.Equal("DUP-01", sameNumber.EmployeeNumber);

        // Required values, lengths and date ordering.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("   "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("BAD-NAME", firstName: "   "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("BAD-LAST", lastName: "   "), default));
        foreach (var invalid in new[]
        {
            Input(new string('N', 51), firstName: "Valid"),
            Input("LEN-01", firstName: new string('F', 101)),
            Input("LEN-02", lastName: new string('L', 101)),
            Input("LEN-03", middleName: new string('M', 101)),
            Input("LEN-04", nameSuffix: new string('S', 21)),
            Input("LEN-05", preferredName: new string('P', 101)),
            Input("LEN-06", sexCode: new string('X', 31)),
            Input("LEN-07", civilStatusCode: new string('X', 31)),
            Input("LEN-08", nationalityCode: "PHL1"),
            Input("LEN-09", workEmail: new string('a', 255)),
            Input("LEN-10", workPhone: new string('1', 31)),
            Input("LEN-11", workPhoneExtension: new string('1', 11)),
            Input("LEN-12", profilePhoto: new string('p', 501))
        })
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null, invalid, default));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("DATE-01", originalHireDate: DateOnly.MinValue), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("DATE-02", originalHireDate: new DateOnly(2021, 1, 1),
                currentEmploymentStartDate: new DateOnly(2020, 1, 1)), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("DATE-03", originalHireDate: new DateOnly(2020, 1, 1),
                currentEmploymentStartDate: new DateOnly(2021, 1, 1),
                separationDate: new DateOnly(2020, 12, 31)), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("DATE-04", originalHireDate: new DateOnly(2020, 1, 1),
                currentEmploymentStartDate: new DateOnly(2021, 1, 1),
                regularizationDate: new DateOnly(2020, 12, 31)), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("DATE-05", separationReasonId: ResignationReasonGuid), default));

        // Unknown references.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-01", departmentId: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-02", positionId: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-03", employmentTypeId: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-04", employmentStatusId: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-05", workLocationId: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Input("REF-06", separationDate: new DateOnly(2022, 1, 1),
                separationReasonId: Guid.NewGuid()), default));

        // Inactive and unassigned reference combinations.
        var inactiveDepartment = new Department
        {
            Code = "INACTIVE-DEPT", Name = "Inactive Department", IsActive = false
        };
        inactiveDepartment.Validate();
        db.Departments.Add(inactiveDepartment);
        var inactivePosition = new Position
        {
            Code = "INACTIVE-POS", Title = "Inactive Position", IsActive = false
        };
        inactivePosition.Validate();
        db.Positions.Add(inactivePosition);
        var unassignedPosition = new Position
        {
            Code = "UNASSIGNED", Title = "Unassigned Position", IsActive = true
        };
        unassignedPosition.Validate();
        db.Positions.Add(unassignedPosition);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("REF-07", departmentId: inactiveDepartment.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("REF-08", positionId: inactivePosition.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("REF-09", positionId: unassignedPosition.Id), default));

        var inactiveType = new EmploymentType
        {
            Code = "INACTIVE-TYPE", Name = "Inactive Type", IsActive = false
        };
        inactiveType.Validate();
        db.EmploymentTypes.Add(inactiveType);
        var inactiveStatus = new EmploymentStatus
        {
            Code = "INACTIVE-STATUS", Name = "Inactive Status", AllowsAccess = false, IsActive = false
        };
        inactiveStatus.Validate();
        db.EmploymentStatuses.Add(inactiveStatus);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("REF-10", employmentTypeId: inactiveType.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("REF-11", employmentStatusId: inactiveStatus.Id), default));

        // Reporting relationships: self-supervision, unknown/archived supervisors and cycles.
        var managerA = await service.SaveAsync(null, Input("CYC-A"), default);
        var managerB = await service.SaveAsync(null, Input("CYC-B", reportsToEmployeeId: managerA.Id), default);
        var managerC = await service.SaveAsync(null, Input("CYC-C", reportsToEmployeeId: managerB.Id), default);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(managerA.Id,
            Input("CYC-A", reportsToEmployeeId: managerA.Id, rowVersion: managerA.RowVersion), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(managerA.Id,
            Input("CYC-A", reportsToEmployeeId: managerC.Id, rowVersion: managerA.RowVersion), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("CYC-D", reportsToEmployeeId: Guid.NewGuid()), default));

        var toArchive = await service.SaveAsync(null, Input("CYC-ARCH"), default);
        await service.ArchiveAsync(toArchive.Id, toArchive.RowVersion, Guid.NewGuid(), default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
            Input("CYC-E", reportsToEmployeeId: toArchive.Id), default));
        Assert.True(await repository.EmployeeNumberExistsAsync("CYC-A", null, default));
    }

    [Fact]
    public async Task DirectorySearchFiltersPagingAndArchiveFlagsAreDeterministic()
    {
        var (db, _, service) = await CreateAsync();
        await using var _ = db;

        var emp01 = await service.SaveAsync(null, Input("EMP-01", firstName: "Alex", middleName: "Maria",
            lastName: "Santos", preferredName: "Ally"), default);
        var emp02 = await service.SaveAsync(null, Input("EMP-02", firstName: "Alex", middleName: "Lee",
            lastName: "Cruz", nameSuffix: "Jr", positionId: OrganizationSeeder.ManagerPositionId,
            employmentTypeId: OrganizationSeeder.ContractualTypeId), default);
        var emp03 = await service.SaveAsync(null, Input("EMP-03", firstName: "Jamie", lastName: "Reyes",
            departmentId: OrganizationSeeder.AdminDepartmentId, positionId: OrganizationSeeder.HrOfficerPositionId,
            employmentTypeId: OrganizationSeeder.ContractualTypeId,
            employmentStatusId: OrganizationSeeder.ResignedStatusId,
            separationDate: new DateOnly(2023, 1, 1), separationReasonId: ResignationReasonGuid), default);
        var emp04 = await service.SaveAsync(null, Input("EMP-04", firstName: "Taylor", lastName: "Morgan"), default);
        await service.ArchiveAsync(emp04.Id, emp04.RowVersion, Guid.NewGuid(), default);

        var all = await service.DirectoryAsync(new EmployeeDirectoryQuery(), false, default);
        Assert.Equal(4, all.Total); // Seeded ADMIN-001 + EMP-01..EMP-03.
        Assert.Equal(new[] { "ADMIN-001", "EMP-01", "EMP-02", "EMP-03" },
            all.Items.Select(e => e.EmployeeNumber).ToArray());

        var page1 = await service.DirectoryAsync(new EmployeeDirectoryQuery { Page = 1, PageSize = 2 }, false, default);
        Assert.Equal(4, page1.Total);
        Assert.Equal(new[] { "ADMIN-001", "EMP-01" }, page1.Items.Select(e => e.EmployeeNumber).ToArray());
        var page2 = await service.DirectoryAsync(new EmployeeDirectoryQuery { Page = 2, PageSize = 2 }, false, default);
        Assert.Equal(4, page2.Total);
        Assert.Equal(new[] { "EMP-02", "EMP-03" }, page2.Items.Select(e => e.EmployeeNumber).ToArray());
        var page3 = await service.DirectoryAsync(new EmployeeDirectoryQuery { Page = 3, PageSize = 2 }, false, default);
        Assert.Equal(4, page3.Total);
        Assert.Empty(page3.Items);

        Assert.Equal(new[] { "EMP-01", "EMP-02" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "alex" }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-01" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "  alex   santos " }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-01" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "maria" }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-02" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "JR" }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-01" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "ally" }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-01", "EMP-02", "EMP-03" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "emp-0" }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-01", "EMP-02", "EMP-03", "EMP-04" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery { Search = "emp-0", IncludeArchived = true },
                false, default)).Items.Select(e => e.EmployeeNumber).ToArray());

        Assert.Equal(new[] { "EMP-01", "EMP-02" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { DepartmentId = OrganizationSeeder.HrDepartmentId }, false, default))
            .Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "ADMIN-001", "EMP-02" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { PositionId = OrganizationSeeder.ManagerPositionId }, false, default))
            .Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-02", "EMP-03" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { EmploymentTypeId = OrganizationSeeder.ContractualTypeId }, false, default))
            .Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-03" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { EmploymentStatusId = OrganizationSeeder.ResignedStatusId }, false, default))
            .Items.Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "EMP-02" }, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery
            {
                Search = "alex", DepartmentId = OrganizationSeeder.HrDepartmentId,
                PositionId = OrganizationSeeder.ManagerPositionId,
                EmploymentTypeId = OrganizationSeeder.ContractualTypeId,
                EmploymentStatusId = OrganizationSeeder.ActiveStatusId
            }, false, default)).Items.Select(e => e.EmployeeNumber).ToArray());

        var archivedOnly = await service.DirectoryAsync(new EmployeeDirectoryQuery { ArchivedOnly = true }, false, default);
        Assert.Equal(1, archivedOnly.Total);
        Assert.Equal(emp04.Id, Assert.Single(archivedOnly.Items).Id);
        var archivedOnlyWithInclude = await service.DirectoryAsync(
            new EmployeeDirectoryQuery { ArchivedOnly = true, IncludeArchived = true }, false, default);
        Assert.Equal(emp04.Id, Assert.Single(archivedOnlyWithInclude.Items).Id);
        Assert.Equal(5, (await service.DirectoryAsync(new EmployeeDirectoryQuery { IncludeArchived = true },
            false, default)).Total);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DirectoryAsync(new EmployeeDirectoryQuery { Page = 0 }, false, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DirectoryAsync(new EmployeeDirectoryQuery { PageSize = 0 }, false, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DirectoryAsync(new EmployeeDirectoryQuery { PageSize = 101 }, false, default));
    }

    [Fact]
    public async Task ScopedReadsRestrictListDirectoryAndDetail()
    {
        var (db, repository, globalService) = await CreateAsync();
        await using var _ = db;

        var manager = await globalService.SaveAsync(null, Input("SCOPE-MGR", firstName: "Mina",
            lastName: "Manager"), default);
        var report = await globalService.SaveAsync(null, Input("SCOPE-REP", firstName: "Rico",
            lastName: "Report", departmentId: OrganizationSeeder.AdminDepartmentId,
            reportsToEmployeeId: manager.Id), default);
        var peer = await globalService.SaveAsync(null, Input("SCOPE-PEER", firstName: "Pia",
            lastName: "Peer", departmentId: OrganizationSeeder.AdminDepartmentId), default);
        var colleague = await globalService.SaveAsync(null, Input("SCOPE-COL", firstName: "Cora",
            lastName: "Colleague"), default);

        var resolver = new FixedScopeResolver(EmployeeReadScope.Global);
        var service = new EmployeeService(repository, resolver);

        var global = await service.ListAsync(false, true, default);
        Assert.Equal(5, global.Count());

        resolver.Scope = EmployeeReadScope.None;
        Assert.Empty(await service.ListAsync(false, true, default));
        Assert.Equal(0, (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Total);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(manager.Id, true, default));

        resolver.Scope = new EmployeeReadScope(false, manager.Id, IncludeOwn: true, false, []);
        Assert.Equal(new[] { manager.Id }, (await service.ListAsync(false, true, default)).Select(e => e.Id).ToArray());
        Assert.Equal(new[] { "SCOPE-MGR" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items
                .Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(manager.Id, (await service.GetAsync(manager.Id, true, default)).Id);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(report.Id, true, default));

        resolver.Scope = new EmployeeReadScope(false, manager.Id, false, IncludeTeam: true, []);
        Assert.Equal(new[] { "SCOPE-MGR", "SCOPE-REP" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items
                .Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(report.Id, (await service.GetAsync(report.Id, true, default)).Id);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(peer.Id, true, default));
        Assert.Equal(0, (await service.DirectoryAsync(
            new EmployeeDirectoryQuery { Search = "peer" }, true, default)).Total);

        resolver.Scope = new EmployeeReadScope(false, null, false, false,
            [OrganizationSeeder.AdminDepartmentId]);
        Assert.Equal(new[] { "ADMIN-001", "SCOPE-PEER", "SCOPE-REP" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items
                .OrderBy(e => e.EmployeeNumber).Select(e => e.EmployeeNumber).ToArray());
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(colleague.Id, true, default));
        Assert.Equal(report.Id, (await service.GetAsync(report.Id, true, default)).Id);

        resolver.Scope = new EmployeeReadScope(false, peer.Id, IncludeOwn: true, false,
            [OrganizationSeeder.HrDepartmentId]);
        Assert.Equal(new[] { "SCOPE-COL", "SCOPE-MGR", "SCOPE-PEER" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items
                .OrderBy(e => e.EmployeeNumber).Select(e => e.EmployeeNumber).ToArray());

        resolver.Scope = new EmployeeReadScope(false, null, IncludeOwn: true, IncludeTeam: true, []);
        Assert.Empty(await service.ListAsync(false, true, default));

        // Archive visibility remains governed by the scope and the archive query flags.
        resolver.Scope = new EmployeeReadScope(false, null, false, false,
            [OrganizationSeeder.HrDepartmentId]);
        var archivedColleague = await service.ArchiveAsync(colleague.Id, colleague.RowVersion, Guid.NewGuid(), default);
        Assert.Equal(new[] { "SCOPE-MGR" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items
                .Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(new[] { "SCOPE-COL", "SCOPE-MGR" },
            (await service.DirectoryAsync(new EmployeeDirectoryQuery { IncludeArchived = true }, true, default)).Items
                .Select(e => e.EmployeeNumber).ToArray());
        Assert.Equal(archivedColleague.Id, Assert.Single((await service.DirectoryAsync(
            new EmployeeDirectoryQuery { ArchivedOnly = true }, true, default)).Items).Id);
    }

    [Fact]
    public async Task ArchiveSetsAuditFieldsInvalidatesAccessAndPreventsFurtherChanges()
    {
        var (db, _, service) = await CreateAsync();
        await using var _ = db;

        var employee = await service.SaveAsync(null, Input("ARCH-01"), default);
        var actor = Guid.NewGuid();
        var entityBefore = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == employee.Id);
        var archived = await service.ArchiveAsync(employee.Id, employee.RowVersion, actor, default);

        Assert.True(archived.IsArchived);
        Assert.NotNull(archived.ArchivedAtUtc);
        Assert.Equal(actor, archived.ArchivedByUserId);
        Assert.NotNull(archived.UpdatedAtUtc);
        Assert.Equal("ARCH-01", archived.EmployeeNumber);
        Assert.DoesNotContain(await service.ListAsync(false, true, default), e => e.Id == employee.Id);
        Assert.Contains(await service.ListAsync(true, true, default), e => e.Id == employee.Id);
        Assert.DoesNotContain((await service.DirectoryAsync(new EmployeeDirectoryQuery(), true, default)).Items,
            e => e.Id == employee.Id);
        Assert.Contains((await service.DirectoryAsync(new EmployeeDirectoryQuery { IncludeArchived = true },
            true, default)).Items, e => e.Id == employee.Id);
        Assert.Equal(employee.Id, Assert.Single((await service.DirectoryAsync(
            new EmployeeDirectoryQuery { ArchivedOnly = true }, true, default)).Items).Id);

        var entityAfter = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == employee.Id);
        Assert.NotEqual(entityBefore.AccessStamp, entityAfter.AccessStamp);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(employee.Id,
            Input("ARCH-01", rowVersion: archived.RowVersion), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ArchiveAsync(employee.Id, archived.RowVersion, Guid.NewGuid(), default));

        var second = await service.SaveAsync(null, Input("ARCH-02"), default);
        await Assert.ThrowsAsync<StaleRecordException>(() =>
            service.ArchiveAsync(second.Id, [1], Guid.NewGuid(), default));
        await Assert.ThrowsAsync<StaleRecordException>(() =>
            service.SaveAsync(second.Id, Input("ARCH-02", rowVersion: [1]), default));
    }
}
