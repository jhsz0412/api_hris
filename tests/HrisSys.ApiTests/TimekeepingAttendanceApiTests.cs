using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Approvals.Application;
using Identity.Application.DTOs;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Application.DTOs;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Timekeeping.Application;
using Timekeeping.Domain;
using Timekeeping.Infrastructure;
using Timekeeping.Infrastructure.Persistence;
using Timekeeping.Infrastructure.Repositories;

namespace HrisSys.ApiTests;

public sealed class TimekeepingAttendanceApiTests : WebApplicationFactory<Program>
{
    [Theory]
    [InlineData(AttendanceApplicationType.Dtr, AttendanceApproval.Code)]
    [InlineData(AttendanceApplicationType.ExcuseTardiness, AttendanceApproval.Code)]
    [InlineData(AttendanceApplicationType.OfficialBusiness, AttendanceApproval.OfficialBusinessCode)]
    [InlineData(AttendanceApplicationType.RemoteWork, AttendanceApproval.Code)]
    [InlineData(AttendanceApplicationType.Undertime, AttendanceApproval.Code)]
    [InlineData(AttendanceApplicationType.RestDayWork, AttendanceApproval.Code)]
    public async Task AttendanceOutcomeIsIdempotentAndCancellationRetainsTheAuthorizedSnapshot(AttendanceApplicationType type, string code)
    {
        using var client = await StartAsync();
        const string root = "/api/timekeeping/applications";
        var options = (await client.GetFromJsonAsync<AttendanceApplicationOptions>(root + "/options"))!;
        var employee = options.Employees.First().Id;
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TimekeepingDbContext>();
        var row = new AttendanceApplication { CompanyId = Company.DefaultId, EmployeeId = employee,
            Type = type, ApplicationDate = options.LocalToday };
        row.Edit(null, options.LocalToday, options.LocalToday, "Correct missing time", null, null, null);
        var start = new DateTimeOffset(options.LocalToday.ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(8));
        var window = new ExpectedWorkInterval(start, start.AddHours(1));
        var snapshot = System.Text.Json.JsonSerializer.Serialize(new { windows = new[] { window }, requiresOvertime = true },
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        row.Submit(Guid.NewGuid(), employee, snapshot, DateTime.UtcNow);
        db.AttendanceApplications.Add(row);
        await db.SaveChangesAsync();
        var outcome = new ApprovalOutcomeV1(Guid.NewGuid(), row.CompanyId, code, row.Id, employee,
            Guid.NewGuid(), row.SubmissionKey!.Value, ApprovalOutcome.Approved, DateTime.UtcNow);
        var handler = scope.ServiceProvider.GetServices<IApprovalOutcomeHandler>().Single(item => item.ApplicationTypeCode == code);
        using var company = scope.ServiceProvider.GetRequiredService<IAttendanceBackgroundCompany>().Enter(row.CompanyId);
        var reader = scope.ServiceProvider.GetRequiredService<IAttendanceAuthorizationReader>();
        var store = scope.ServiceProvider.GetRequiredService<IAttendanceApplicationStore>();
        Assert.Equal(1, await store.OutstandingAsync(row.CompanyId, employee, default));
        await handler.ApplyAsync(outcome, default);
        await handler.ApplyAsync(outcome, default);
        var approved = (await db.AttendanceApplications.AsNoTracking().SingleAsync());
        Assert.Equal(AttendanceApplicationStatus.Approved, approved.Status);
        var authorization = Assert.Single(await db.AttendanceAuthorizations.AsNoTracking().ToArrayAsync());
        Assert.Equal(outcome.RequestId, authorization.ApprovalRequestId);
        Assert.Equal(snapshot, authorization.SnapshotJson);
        Assert.Single(await reader.ApprovedAsync(row.CompanyId, employee, row.From, row.To, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reader.ApprovedAsync(Guid.NewGuid(), employee, row.From, row.To, default));
        var placement = type is AttendanceApplicationType.OfficialBusiness or AttendanceApplicationType.RemoteWork or AttendanceApplicationType.RestDayWork;
        Assert.Equal(placement, await store.HasWorkConflictAsync(row.CompanyId, employee, row.From, window, false, default));
        Assert.Equal(placement && type != AttendanceApplicationType.RestDayWork,
            await store.HasWorkConflictAsync(row.CompanyId, employee, row.From, window, true, default));
        var overview = await client.GetFromJsonAsync<AttendanceOverview>($"{root}/overview?from={row.From:yyyy-MM-dd}&to={row.To:yyyy-MM-dd}");
        Assert.Equal(1, overview!.ApprovedCount);
        Assert.Equal(row.From, Assert.Single(overview.Days).WorkDate);
        var history = await client.GetFromJsonAsync<EmployeeAttendanceHistory>($"{root}/employees/{employee}");
        Assert.Equal(row.Id, Assert.Single(history!.Applications).Id);
        Assert.Equal(0, history.OutstandingCount);
        var cancelled = await client.PostAsJsonAsync($"{root}/{row.Id}/cancel",
            new AttendanceApplicationAction(approved.Version, AttendanceApplicationStatus.Cancelled, "New evidence"));
        cancelled.EnsureSuccessStatusCode();
        Assert.Equal(AttendanceApplicationStatus.Cancelled, (await db.AttendanceApplications.AsNoTracking().SingleAsync()).Status);
        Assert.Single(await db.AttendanceAuthorizations.AsNoTracking().ToArrayAsync());
        Assert.Single(await db.AttendanceApprovalReceipts.AsNoTracking().ToArrayAsync());
        Assert.Empty(await reader.ApprovedAsync(row.CompanyId, employee, row.From, row.To, default));
        Assert.False(await store.HasWorkConflictAsync(row.CompanyId, employee, row.From, window, false, default));
    }

    [Fact]
    public async Task AttendanceApplicationsPreserveOwnersAndAuditScopedDraftEdits()
    {
        using var client = await StartAsync();
        const string root = "/api/timekeeping/applications";
        var options = (await client.GetFromJsonAsync<AttendanceApplicationOptions>(root + "/options"))!;
        var employee = options.Employees.First();
        var input = new AttendanceApplicationInput(AttendanceApplicationType.Dtr, employee.Id, options.LocalToday, options.LocalToday,
            "Missing entry", "Check original source", null);
        var response = await client.PostAsJsonAsync(root, input);
        response.EnsureSuccessStatusCode();
        var draft = (await response.Content.ReadFromJsonAsync<AttendanceApplicationView>())!;
        Assert.Equal("Draft", draft.Item.Status);
        Assert.Equal(employee.Id, draft.Item.EmployeeId);
        Assert.StartsWith("ATT-", draft.Item.Number);
        Assert.Single(draft.History);
        var edited = await client.PutAsJsonAsync($"{root}/{draft.Item.Id}", input with
        {
            Reason = "Corrected explanation", Version = draft.Version
        });
        edited.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"{root}/{draft.Item.Id}",
            input with { Version = draft.Version })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(root,
            input with { Type = AttendanceApplicationType.Cto })).StatusCode);
        var current = Assert.Single((await client.GetFromJsonAsync<AttendanceApplicationRow[]>(root))!);
        Assert.Equal(draft.Item.Id, current.Id);
    }

    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<TimekeepingDbContext>>();
            services.AddDbContext<TimekeepingDbContext>(o => o.UseInMemoryDatabase(database + "-timekeeping"));
        });
    }

    private HttpClient CreateBrowserClient(Guid? companyId = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", (companyId ?? Company.DefaultId).ToString());
        return client;
    }

    private async Task<HttpClient> StartAsync()
    {
        var client = CreateBrowserClient();
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await LoginAsync(client, "administrator", password);
        return client;
    }

    private static async Task LoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }

    private static void Select(HttpClient client, Guid companyId)
    {
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Id", companyId.ToString());
    }

    private static object Payload(string number, Guid departmentId, Guid positionId, string? biometricsId = null,
        Guid? reportsTo = null, string? firstName = null, string? lastName = null, byte[]? rowVersion = null) => new
    {
        employeeNumber = number,
        firstName = firstName ?? "Test",
        lastName = lastName ?? number,
        biometricsId,
        departmentId,
        positionId,
        reportsToEmployeeId = reportsTo,
        employmentTypeId = OrganizationSeeder.PermanentTypeId,
        employmentStatusId = OrganizationSeeder.ActiveStatusId,
        originalHireDate = "2020-01-01",
        currentEmploymentStartDate = "2020-01-01",
        rowVersion
    };

    private static async Task<EmployeeResponse> CreateEmployeeAsync(HttpClient admin, object payload)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", payload);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<UserResponse> CreateUserAsync(HttpClient admin, string username, Guid? employeeId = null)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    private async Task<Guid> PermissionIdAsync(HttpClient admin, string code)
    {
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        return permissions.Single(p => p.Code == code).Id;
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, Guid permissionId)
    {
        var create = await admin.PostAsJsonAsync("/api/roles", new { name });
        create.EnsureSuccessStatusCode();
        var role = (await create.Content.ReadFromJsonAsync<RoleResponse>())!;
        var permissions = await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = new[] { permissionId }, rowVersion = role.RowVersion });
        permissions.EnsureSuccessStatusCode();
        return role;
    }

    private static async Task AssignRoleAsync(HttpClient admin, UserResponse user, Guid roleId,
        params object[] scopes)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles",
            new { assignments = new[] { new { roleId, scopes } }, rowVersion = user.RowVersion });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<Guid> CreateCompanyAsync(HttpClient admin, string code)
    {
        var response = await admin.PostAsJsonAsync("/api/companies", new
        {
            code, legalName = $"Company {code}", displayName = $"Company {code}", country = "PH",
            currency = "PHP", timeZone = "Asia/Manila", isActive = true
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CompanyResponse>())!.Id;
    }

    private static RawAttendanceSourceBatch December28Fixture(string code) => new("Simulation", "local-simulation", "Asia/Manila",
    [
        new(1, code, new DateTime(2026, 12, 28, 7, 55, 0), "0", "1", "0", "SIM-TERMINAL-01", "Simulation Terminal", "Simulation Office", null, "SIM-20261228-0001"),
        new(2, code, new DateTime(2026, 12, 28, 17, 5, 0), "1", "1", "0", "SIM-TERMINAL-01", "Simulation Terminal", "Simulation Office", null, "SIM-20261228-0002")
    ]);

    private async Task<RawAttendanceImportResult> SeedAttendanceAsync(Guid companyId,
        RawAttendanceSourceBatch[]? batches, string? simulationBiometricsId)
    {
        using var scope = Services.CreateScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var timekeeping = scope.ServiceProvider.GetRequiredService<TimekeepingDbContext>();
        using var orgSetup = organization.BeginSetupScope();
        using var tkSetup = timekeeping.BeginSetupScope();
        var import = new RawAttendanceImportService(new LocalRawAttendanceSource(timekeeping),
            new TimekeepingOrganizationDirectory(organization), new RawAttendanceRepository(timekeeping),
            TimeProvider.System);
        if (simulationBiometricsId is not null)
            return await import.ImportBatchAsync(companyId, December28Fixture(simulationBiometricsId), default);
        Assert.NotNull(batches);
        return await import.ImportBatchAsync(companyId, batches![0], default);
    }

    private async Task<(Guid CompanyId, Guid EmployeeId)> SeedCompanyBEmployeeAndAttendanceAsync(Guid companyId)
    {
        using var scope = Services.CreateScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var timekeeping = scope.ServiceProvider.GetRequiredService<TimekeepingDbContext>();
        using var orgSetup = organization.BeginSetupScope();
        using var tkSetup = timekeeping.BeginSetupScope();
        var department = new Department { CompanyId = companyId, Code = "OPS", Name = "B Operations" };
        department.Validate();
        var position = new Position { CompanyId = companyId, Code = "STAFF", Title = "Staff", IsActive = true };
        position.Validate();
        var type = new EmploymentType { CompanyId = companyId, Code = "REG", Name = "Regular", IsActive = true };
        type.Validate();
        var status = new EmploymentStatus
        {
            CompanyId = companyId, Code = "ACTIVE", Name = "Active", IsActive = true, AllowsAccess = true
        };
        status.Validate();
        var employee = new Employee
        {
            CompanyId = companyId,
            EmployeeNumber = "B-EMP-1",
            FirstName = "Bea",
            LastName = "Second",
            BiometricsId = "000700",
            DepartmentId = department.Id,
            PositionId = position.Id,
            EmploymentTypeId = type.Id,
            EmploymentStatusId = status.Id,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        employee.Validate();
        organization.Departments.Add(department);
        organization.Positions.Add(position);
        organization.EmploymentTypes.Add(type);
        organization.EmploymentStatuses.Add(status);
        organization.DepartmentPositions.Add(new DepartmentPosition
        {
            CompanyId = companyId, DepartmentId = department.Id, PositionId = position.Id, IsActive = true
        });
        organization.Employees.Add(employee);
        await organization.SaveChangesAsync();

        var import = new RawAttendanceImportService(new LocalRawAttendanceSource(timekeeping),
            new TimekeepingOrganizationDirectory(organization), new RawAttendanceRepository(timekeeping),
            TimeProvider.System);
        var result = await import.ImportBatchAsync(companyId, new RawAttendanceSourceBatch("ZKBioTime", "zk-b",
            "Asia/Manila",
            [
                new RawAttendanceSourceRecord(41, "000700", new DateTime(2026, 12, 28, 13, 0, 0), "0", "1", "0",
                    "ZK-B", "B Terminal", "B Lobby", null, "B-1"),
                new RawAttendanceSourceRecord(42, "000701", new DateTime(2026, 12, 28, 13, 5, 0), "0", "1", "0",
                    "ZK-B", "B Terminal", "B Lobby", null, "B-2")
            ]), default);
        Assert.Equal(new RawAttendanceImportResult(2, 0, 1, 1), result);
        return (companyId, employee.Id);
    }

    [Fact]
    public async Task AttendanceReadRequiresSingleCompanyPermissionAndSession()
    {
        using var admin = await StartAsync();
        var employee = await CreateEmployeeAsync(admin, Payload("API-TK-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000501",
            firstName: "Tess", lastName: "Keeper"));
        Assert.Equal("000501", employee.BiometricsId);
        await SeedAttendanceAsync(Company.DefaultId, null, "000501");

        // A plain user without the Timekeeping permission is denied.
        await CreateUserAsync(admin, "tkplain");
        using var plain = CreateBrowserClient();
        await LoginAsync(plain, "tkplain", password);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/timekeeping/attendance")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/timekeeping/attendance/options")).StatusCode);

        // The permission-bearing role can read the company's raw attendance and options.
        var readId = await PermissionIdAsync(admin, "timekeeping.attendance.read");
        var readerRole = await CreateRoleAsync(admin, "AttendanceReader", readId);
        var readerUser = await CreateUserAsync(admin, "tkreader", employee.Id);
        await AssignRoleAsync(admin, readerUser, readerRole.Id, new { scopeType = ScopeType.Organization });
        using var reader = CreateBrowserClient();
        await LoginAsync(reader, "tkreader", password);
        var page = await reader.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.NotNull(page);
        Assert.Equal(2, page!.Total);
        Assert.All(page.Items, item => Assert.True(item.IsSimulated));
        Assert.All(page.Items, item => Assert.Equal("000501", item.BiometricId));
        Assert.All(page.Items, item => Assert.Equal(employee.Id, item.EmployeeId));
        var options = await reader.GetFromJsonAsync<RawAttendanceOptionsResponse>(
            "/api/timekeeping/attendance/options");
        Assert.Equal("Asia/Manila", options!.TimeZoneId);
        Assert.Contains(options.Employees, x => x.Id == employee.Id && x.BiometricsId == "000501");

        // Anonymous requests are challenged.
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/timekeeping/attendance")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/timekeeping/attendance/options")).StatusCode);

        // Missing company selection is forbidden by the company guard.
        using var noCompany = CreateBrowserClient(Company.DefaultId);
        noCompany.DefaultRequestHeaders.Remove("X-Company-Id");
        await LoginAsync(noCompany, "tkreader", password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await noCompany.GetAsync("/api/timekeeping/attendance")).StatusCode);

        // Timekeeping endpoints require exactly one selected company.
        var companyB = await CreateCompanyAsync(admin, "B");
        using var combined = new HttpRequestMessage(HttpMethod.Get, "/api/timekeeping/attendance");
        combined.Headers.Add("X-Company-Ids", $"{Company.DefaultId},{companyB}");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(combined)).StatusCode);
        using var combinedOptions = new HttpRequestMessage(HttpMethod.Get, "/api/timekeeping/attendance/options");
        combinedOptions.Headers.Add("X-Company-Ids", $"{Company.DefaultId},{companyB}");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(combinedOptions)).StatusCode);
    }

    [Fact]
    public async Task AttendanceScopesFiltersPaginationAndCompanyIsolationWorkOverHttp()
    {
        using var admin = await StartAsync();
        var manager = await CreateEmployeeAsync(admin, Payload("API-TK-M",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000700",
            firstName: "Mina", lastName: "Manager"));
        var report = await CreateEmployeeAsync(admin, Payload("API-TK-R",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000701",
            reportsTo: manager.Id, firstName: "Rico", lastName: "Report"));
        var peer = await CreateEmployeeAsync(admin, Payload("API-TK-P",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000702",
            firstName: "Pia", lastName: "Peer"));
        var colleague = await CreateEmployeeAsync(admin, Payload("API-TK-C",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000703",
            firstName: "Cora", lastName: "Colleague"));

        // Biometric IDs are exposed, searchable, unique, and protected from cross-employee reuse.
        var search = await admin.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("000701")}");
        Assert.Equal(report.Id, Assert.Single(search!.Items).Id);
        Assert.Equal("000701", search.Items[0].BiometricsId);
        var duplicate = await admin.PostAsJsonAsync("/api/organization/employees", Payload("API-TK-DUP",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000701"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var reuse = await admin.PutAsJsonAsync($"/api/organization/employees/{peer.Id}", Payload("API-TK-P",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId, "000701",
            firstName: "Pia", lastName: "Peer", rowVersion: peer.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, reuse.StatusCode);

        Assert.Equal(new RawAttendanceImportResult(2, 0, 2, 0),
            await SeedAttendanceAsync(Company.DefaultId, null, "000700"));
        Assert.Equal(new RawAttendanceImportResult(5, 0, 4, 1), await SeedAttendanceAsync(Company.DefaultId,
        [
            new RawAttendanceSourceBatch("ZKBioTime", "zk-local", "Asia/Manila",
            [
                new RawAttendanceSourceRecord(21, "000700", new DateTime(2026, 12, 29, 8, 0, 0), "0", "1", "0",
                    "ZK-1", "ZK Terminal", "Lobby", null, "ZK-M2"),
                new RawAttendanceSourceRecord(22, "000701", new DateTime(2026, 12, 28, 9, 0, 0), "0", "1", "0",
                    "ZK-1", "ZK Terminal", "Lobby", null, "ZK-R1"),
                new RawAttendanceSourceRecord(23, "000702", new DateTime(2026, 12, 28, 10, 0, 0), "0", "1", "0",
                    "ZK-1", "ZK Terminal", "Lobby", null, "ZK-P1"),
                new RawAttendanceSourceRecord(24, "000703", new DateTime(2026, 12, 28, 11, 0, 0), "0", "1", "0",
                    "ZK-1", "ZK Terminal", "Lobby", null, "ZK-C1"),
                new RawAttendanceSourceRecord(25, "999999", new DateTime(2026, 12, 28, 12, 0, 0), "0", "1", "0",
                    "ZK-1", "ZK Terminal", "Lobby", null, "ZK-U1")
            ])
        ], null));

        var companyB = await CreateCompanyAsync(admin, "B");
        var (_, companyBEmployeeId) = await SeedCompanyBEmployeeAndAttendanceAsync(companyB);

        var readId = await PermissionIdAsync(admin, "timekeeping.attendance.read");
        var teamRole = await CreateRoleAsync(admin, "AttendanceTeamReader", readId);
        var departmentRole = await CreateRoleAsync(admin, "AttendanceDepartmentReader", readId);
        var ownRole = await CreateRoleAsync(admin, "AttendanceOwnReader", readId);
        var globalRole = await CreateRoleAsync(admin, "AttendanceGlobalReader", readId);

        var teamUser = await CreateUserAsync(admin, "tk.team", manager.Id);
        await AssignRoleAsync(admin, teamUser, teamRole.Id, new { scopeType = ScopeType.Team });
        var departmentUser = await CreateUserAsync(admin, "tk.department", colleague.Id);
        await AssignRoleAsync(admin, departmentUser, departmentRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        var ownUser = await CreateUserAsync(admin, "tk.own", report.Id);
        await AssignRoleAsync(admin, ownUser, ownRole.Id, new { scopeType = ScopeType.Own });
        var globalUser = await CreateUserAsync(admin, "tk.global", peer.Id);
        await AssignRoleAsync(admin, globalUser, globalRole.Id, new { scopeType = ScopeType.Organization });

        using var global = CreateBrowserClient();
        await LoginAsync(global, "tk.global", password);
        var all = await global.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal(7, all!.Total);
        Assert.Equal(new RawAttendanceSummary(6, 1, 1), all.Summary);
        Assert.All(all.Items, item => Assert.Equal(Company.DefaultId, item.CompanyId));
        var simulated = all.Items.Single(x => x.SourceTransactionId == "SIM-20261228-0002");
        Assert.True(simulated.IsSimulated);
        Assert.Equal(manager.Id, simulated.EmployeeId);
        Assert.Equal("API-TK-M", simulated.EmployeeNumber);
        Assert.Equal("Mina Manager", simulated.EmployeeName);
        Assert.Equal("000700", simulated.BiometricId);
        Assert.Equal("Simulation Terminal", simulated.TerminalAlias);
        Assert.Equal("Simulation Office", simulated.AreaAlias);
        var normal = all.Items.Single(x => x.SourceTransactionId == "ZK-R1");
        Assert.False(normal.IsSimulated);
        Assert.Equal(report.Id, normal.EmployeeId);
        Assert.Equal("API-TK-R", normal.EmployeeNumber);
        Assert.Equal("Rico Report", normal.EmployeeName);
        Assert.Equal("ZK Terminal", normal.TerminalAlias);
        var unmatched = all.Items.Single(x => x.SourceTransactionId == "ZK-U1");
        Assert.Null(unmatched.EmployeeId);
        Assert.Null(unmatched.EmployeeNumber);
        Assert.Null(unmatched.EmployeeName);
        Assert.Equal("999999", unmatched.BiometricId);

        var filteredPunches = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            $"/api/timekeeping/attendance?search=Mina&departmentId={OrganizationSeeder.HrDepartmentId}&punchKind=TimeOut&dataSource=Sample&mapping=Matched&device=SIM-TERMINAL-01");
        Assert.Equal(simulated.SourceTransactionId, Assert.Single(filteredPunches!.Items).SourceTransactionId);
        Assert.Equal("Default Company", simulated.CompanyName);
        Assert.False(string.IsNullOrWhiteSpace(simulated.DepartmentName));
        var realUnmatched = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            "/api/timekeeping/attendance?mapping=Unmatched&dataSource=Real&sort=Oldest");
        Assert.Equal(unmatched.SourceTransactionId, Assert.Single(realUnmatched!.Items).SourceTransactionId);

        var oneDay = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            "/api/timekeeping/attendance?fromDate=2026-12-28&toDate=2026-12-28");
        Assert.Equal(6, oneDay!.Total);
        var managerOnly = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            $"/api/timekeeping/attendance?employeeId={manager.Id}");
        Assert.Equal(3, managerOnly!.Total);
        Assert.All(managerOnly.Items, item => Assert.Equal(manager.Id, item.EmployeeId));
        var sorted = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            "/api/timekeeping/attendance?page=1&pageSize=2");
        Assert.Equal(7, sorted!.Total);
        Assert.Equal(2, sorted.Items.Length);
        Assert.Equal(all.Summary, sorted.Summary);
        Assert.Equal("ZK-M2", sorted.Items[0].SourceTransactionId);
        Assert.Equal("SIM-20261228-0002", sorted.Items[1].SourceTransactionId);
        var lastPage = await global.GetFromJsonAsync<RawAttendancePageResponse>(
            "/api/timekeeping/attendance?page=4&pageSize=2");
        Assert.Equal("SIM-20261228-0001",
            Assert.Single(lastPage!.Items).SourceTransactionId);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await global.GetAsync("/api/timekeeping/attendance?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await global.GetAsync("/api/timekeeping/attendance?fromDate=2026-12-29&toDate=2026-12-28")).StatusCode);
        var globalOptions = await global.GetFromJsonAsync<RawAttendanceOptionsResponse>(
            "/api/timekeeping/attendance/options");
        Assert.Equal(5, globalOptions!.Employees.Length);
        Assert.Contains(globalOptions.Employees,
            x => x.Id == manager.Id && x.BiometricsId == "000700" && x.EmployeeNumber == "API-TK-M");
        Assert.DoesNotContain(globalOptions.Employees, x => x.Id == companyBEmployeeId);
        Assert.Contains(globalOptions.Devices, device => device.Id == "SIM-TERMINAL-01");

        using var team = CreateBrowserClient();
        await LoginAsync(team, "tk.team", password);
        var teamPage = await team.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal(4, teamPage!.Total);
        Assert.All(teamPage.Items, item => Assert.Contains(item.EmployeeId, new Guid?[] { manager.Id, report.Id }));
        var reportOnly = await team.GetFromJsonAsync<RawAttendancePageResponse>(
            $"/api/timekeeping/attendance?employeeId={report.Id}");
        Assert.Equal("ZK-R1", Assert.Single(reportOnly!.Items).SourceTransactionId);
        var hidden = await team.GetFromJsonAsync<RawAttendancePageResponse>(
            $"/api/timekeeping/attendance?employeeId={peer.Id}");
        Assert.Equal(0, hidden!.Total);
        Assert.Empty(hidden.Items);
        var hiddenUnmatched = await team.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance?mapping=Unmatched");
        Assert.Equal(new RawAttendanceSummary(0, 0, 0), hiddenUnmatched!.Summary);
        var teamOptions = await team.GetFromJsonAsync<RawAttendanceOptionsResponse>(
            "/api/timekeeping/attendance/options");
        Assert.Equal(2, teamOptions!.Employees.Length);

        using var department = CreateBrowserClient();
        await LoginAsync(department, "tk.department", password);
        var departmentPage = await department.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal(4, departmentPage!.Total);
        Assert.All(departmentPage.Items,
            item => Assert.Contains(item.EmployeeId, new Guid?[] { manager.Id, colleague.Id }));
        Assert.Equal(2, (await department.GetFromJsonAsync<RawAttendanceOptionsResponse>(
            "/api/timekeeping/attendance/options"))!.Employees.Length);

        using var own = CreateBrowserClient();
        await LoginAsync(own, "tk.own", password);
        var ownPage = await own.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal("ZK-R1", Assert.Single(ownPage!.Items).SourceTransactionId);

        // Company B sees only its own rows and resolves its own employee for the shared biometric ID.
        Select(admin, companyB);
        var companyBPage = await admin.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal(2, companyBPage!.Total);
        Assert.All(companyBPage.Items, item => Assert.Equal(companyB, item.CompanyId));
        var companyBMatched = companyBPage.Items.Single(x => x.SourceTransactionId == "B-1");
        Assert.Equal(companyBEmployeeId, companyBMatched.EmployeeId);
        Assert.Equal("B-EMP-1", companyBMatched.EmployeeNumber);
        Assert.Equal("000700", companyBMatched.BiometricId);
        var companyBUnmatched = companyBPage.Items.Single(x => x.SourceTransactionId == "B-2");
        Assert.Null(companyBUnmatched.EmployeeId);
        Assert.Equal("000701", companyBUnmatched.BiometricId);
        Select(admin, Company.DefaultId);
        var defaultAgain = await admin.GetFromJsonAsync<RawAttendancePageResponse>("/api/timekeeping/attendance");
        Assert.Equal(7, defaultAgain!.Total);
        Assert.All(defaultAgain.Items, item => Assert.Equal(Company.DefaultId, item.CompanyId));

        // A default-company reader cannot switch into company B.
        Select(global, companyB);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await global.GetAsync("/api/timekeeping/attendance")).StatusCode);
    }
}
