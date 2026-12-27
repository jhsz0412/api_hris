using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

namespace HrisSys.ApiTests;

public sealed class EmployeeApiTests : WebApplicationFactory<Program>
{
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
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
        });
    }

    private HttpClient CreateBrowserClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", "11111111-1111-1111-1111-111111111111");
        return client;
    }

    private async Task<HttpClient> StartAsync()
    {
        var client = CreateBrowserClient();
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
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

    private static object Payload(
        string number,
        Guid departmentId,
        Guid positionId,
        Guid? reportsTo = null,
        Guid? employmentTypeId = null,
        Guid? employmentStatusId = null,
        string? firstName = null,
        string? middleName = null,
        string? lastName = null,
        string? nameSuffix = null,
        string? preferredName = null,
        string? dateOfBirth = null,
        string? sexCode = null,
        string? civilStatusCode = null,
        string? nationalityCode = null,
        string? workEmail = null,
        string? workPhone = null,
        string? workPhoneExtension = null,
        string? profilePhoto = null,
        Guid? workLocationId = null,
        string originalHireDate = "2020-01-01",
        string currentEmploymentStartDate = "2020-01-01",
        string? regularizationDate = null,
        string? separationDate = null,
        Guid? separationReasonId = null,
        byte[]? rowVersion = null) => new
    {
        employeeNumber = number,
        firstName = firstName ?? "Test",
        middleName,
        lastName = lastName ?? "Employee",
        nameSuffix,
        preferredName,
        dateOfBirth,
        sexCode,
        civilStatusCode,
        nationalityCode,
        workEmail,
        workPhone,
        workPhoneExtension,
        profilePhoto,
        departmentId,
        positionId,
        reportsToEmployeeId = reportsTo,
        workLocationId,
        employmentTypeId = employmentTypeId ?? OrganizationSeeder.PermanentTypeId,
        employmentStatusId = employmentStatusId ?? OrganizationSeeder.ActiveStatusId,
        originalHireDate,
        currentEmploymentStartDate,
        regularizationDate,
        separationDate,
        separationReasonId,
        rowVersion
    };

    private static async Task<EmployeeResponse> CreateEmployeeAsync(HttpClient admin, object payload)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", payload);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<UserResponse> CreateUserAsync(HttpClient admin, string username, Guid? employeeId = null)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, params Guid[] permissionIds)
    {
        var create = await admin.PostAsJsonAsync("/api/roles", new { name });
        create.EnsureSuccessStatusCode();
        var role = (await create.Content.ReadFromJsonAsync<RoleResponse>())!;
        if (permissionIds.Length > 0)
        {
            var permissions = await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
                new { ids = permissionIds, rowVersion = role.RowVersion });
            permissions.EnsureSuccessStatusCode();
        }
        return role;
    }

    private static async Task AssignRoleAsync(HttpClient admin, UserResponse user, Guid roleId,
        params object[] scopes)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles",
            new { assignments = new[] { new { roleId, scopes } }, rowVersion = user.RowVersion });
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task MultiCompanyReadScopeCombinesSelectedCompaniesAndRejectsUnauthorizedIds()
    {
        using var admin = await StartAsync();
        var secondCompanyId = Guid.NewGuid();
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = db.BeginSetupScope();
            db.Companies.Add(new Company { Id = secondCompanyId, Code = "SECOND", LegalName = "Second Company Ltd.", DisplayName = "Second Company" });
            var department = new Department { CompanyId = secondCompanyId, Code = "OPS", Name = "Second Company Operations" };
            department.Validate();
            db.Departments.Add(department);
            await db.SaveChangesAsync();
        }

        using var combined = new HttpRequestMessage(HttpMethod.Get, "/api/organization/departments");
        combined.Headers.Add("X-Company-Ids", $"{CompanySecurity.DefaultCompanyId},{secondCompanyId}");
        var combinedResponse = await admin.SendAsync(combined);
        combinedResponse.EnsureSuccessStatusCode();
        var departments = (await combinedResponse.Content.ReadFromJsonAsync<DepartmentResponse[]>())!;
        Assert.Contains(departments, department => department.Name == "Second Company Operations");
        Assert.Contains(departments, department => department.Name == "Administration");

        using var ambiguousWrite = new HttpRequestMessage(HttpMethod.Post, "/api/organization/departments")
        {
            Content = JsonContent.Create(new { code = "AMBIG", name = "Ambiguous target" })
        };
        ambiguousWrite.Headers.Add("X-Company-Ids", $"{CompanySecurity.DefaultCompanyId},{secondCompanyId}");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.SendAsync(ambiguousWrite)).StatusCode);

        using var unauthorized = new HttpRequestMessage(HttpMethod.Get, "/api/organization/departments");
        unauthorized.Headers.Add("X-Company-Ids", $"{CompanySecurity.DefaultCompanyId},{Guid.NewGuid()}");
        var rejected = await admin.SendAsync(unauthorized);
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
    }

    [Fact]
    public async Task CompanyLogoUploadReplacementAndRemovalAreAuthenticatedAndValidated()
    {
        using var admin = await StartAsync();
        var company = CompanySecurity.DefaultCompanyId;
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "File", "logo.png");
        var uploaded = await admin.PutAsync($"/api/companies/{company}/logo", form);
        Assert.Equal(HttpStatusCode.NoContent, uploaded.StatusCode);

        var response = await admin.GetAsync($"/api/companies/{company}/logo");
        response.EnsureSuccessStatusCode();
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());

        using var invalidForm = new MultipartFormDataContent();
        var invalid = new ByteArrayContent("not an image"u8.ToArray());
        invalidForm.Add(invalid, "File", "logo.png");
        var rejected = await admin.PutAsync($"/api/companies/{company}/logo", invalidForm);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        var removed = await admin.DeleteAsync($"/api/companies/{company}/logo");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/companies/{company}/logo")).StatusCode);
    }

    [Fact]
    public async Task EmployeeCrudDirectoryPermissionsAndCompatibilityWorkOverHttp()
    {
        using var admin = await StartAsync();
        var workLocations = (await admin.GetFromJsonAsync<DirectoryItem[]>(
            "/api/organization/work-locations"))!;
        var separationReasons = (await admin.GetFromJsonAsync<DirectoryItem[]>(
            "/api/organization/separation-reasons"))!;
        var mainOffice = workLocations.Single(x => x.Name == "Main Office");
        var resignation = separationReasons.Single(x => x.Name == "Resignation");

        var manager = await CreateEmployeeAsync(admin, Payload("API-MGR-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Maria", lastName: "Santos", profilePhoto: "  https://cdn.example.com/api-mgr.png  ",
            workLocationId: mainOffice.Id));
        Assert.Equal("https://cdn.example.com/api-mgr.png", manager.ProfilePhoto);
        Assert.Equal("Human Resources", manager.DepartmentName);
        Assert.Equal("HR Officer", manager.PositionName);
        Assert.Equal("Main Office", manager.WorkLocationName);
        Assert.Equal("Permanent", manager.EmploymentTypeName);
        Assert.Equal("Active", manager.EmploymentStatusName);
        Assert.NotEqual(default, manager.CreatedAtUtc);
        Assert.NotNull(manager.CreatedByUserId);

        var created = await CreateEmployeeAsync(admin, Payload("API-EMP-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            reportsTo: manager.Id, firstName: "Juan", middleName: "Dela", lastName: "Cruz",
            nameSuffix: "Jr.", preferredName: "Johnny", dateOfBirth: "1990-05-06",
            sexCode: "M", civilStatusCode: "S", nationalityCode: "PHL",
            workEmail: "juan@example.com", workPhone: "123", workPhoneExtension: "45",
            profilePhoto: "  /photos/api-juan.png  ", workLocationId: mainOffice.Id,
            originalHireDate: "2021-01-01", currentEmploymentStartDate: "2021-02-01",
            regularizationDate: "2021-08-01"));
        Assert.Equal("API-EMP-01", created.EmployeeNumber);
        Assert.Equal("Juan", created.FirstName);
        Assert.Equal("Dela", created.MiddleName);
        Assert.Equal("Cruz", created.LastName);
        Assert.Equal("Jr.", created.NameSuffix);
        Assert.Equal("Johnny", created.PreferredName);
        Assert.Equal(new DateOnly(1990, 5, 6), created.DateOfBirth);
        Assert.Equal("M", created.SexCode);
        Assert.Equal("S", created.CivilStatusCode);
        Assert.Equal("PHL", created.NationalityCode);
        Assert.Equal("/photos/api-juan.png", created.ProfilePhoto);
        Assert.Equal("Human Resources", created.DepartmentName);
        Assert.Equal("HR Officer", created.PositionName);
        Assert.Equal("Maria Santos", created.SupervisorName);
        Assert.Equal("Main Office", created.WorkLocationName);
        Assert.NotNull(created.CreatedByUserId);
        Assert.Null(created.UpdatedAtUtc);

        // Legacy list route stays an EmployeeResponse[] and includes related names/profile photo.
        var legacy = (await admin.GetFromJsonAsync<EmployeeResponse[]>("/api/organization/employees"))!;
        var listed = legacy.Single(e => e.Id == created.Id);
        Assert.Equal("/photos/api-juan.png", listed.ProfilePhoto);
        Assert.Equal("Maria Santos", listed.SupervisorName);
        Assert.Equal(new DateOnly(1990, 5, 6), listed.DateOfBirth); // Admin has employees.private.

        var detail = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{created.Id}"))!;
        Assert.Equal(created.Id, detail.Id);
        Assert.Equal("juan@example.com", detail.WorkEmail);
        Assert.Equal(new DateOnly(1990, 5, 6), detail.DateOfBirth);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employees/{Guid.NewGuid()}")).StatusCode);

        var searchAndFilters =
            $"/api/organization/employees/directory?page=1&pageSize=1&search={Uri.EscapeDataString("juan cruz")}" +
            $"&departmentId={OrganizationSeeder.HrDepartmentId}&positionId={OrganizationSeeder.HrOfficerPositionId}" +
            $"&employmentTypeId={OrganizationSeeder.PermanentTypeId}&employmentStatusId={OrganizationSeeder.ActiveStatusId}";
        var directory = (await admin.GetFromJsonAsync<EmployeePageResponse>(searchAndFilters))!;
        Assert.Equal(1, directory.Total);
        var directoryRow = Assert.Single(directory.Items);
        Assert.Equal(created.Id, directoryRow.Id);
        Assert.Equal("Maria Santos", directoryRow.SupervisorName);
        Assert.Equal("Main Office", directoryRow.WorkLocationName);
        Assert.Equal("/photos/api-juan.png", directoryRow.ProfilePhoto);
        Assert.Equal(new DateOnly(1990, 5, 6), directoryRow.DateOfBirth);

        var badPage = await admin.GetAsync("/api/organization/employees/directory?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
        var badPageSize = await admin.GetAsync("/api/organization/employees/directory?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, badPageSize.StatusCode);

        // Update replaces payload fields while preserving legacy personal fields sent by the client.
        var updatedResponse = await admin.PutAsJsonAsync($"/api/organization/employees/{created.Id}",
            Payload("API-EMP-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                reportsTo: manager.Id, firstName: "Juan", middleName: "Dela", lastName: "Cruz",
                nameSuffix: "Jr.", preferredName: "Johnny", dateOfBirth: "1990-05-06",
                sexCode: "M", civilStatusCode: "S", nationalityCode: "PHL",
                workEmail: "juan.new@example.com", workPhone: "123", workPhoneExtension: "45",
                profilePhoto: "/photos/api-juan-new.png", workLocationId: mainOffice.Id,
                originalHireDate: "2021-01-01", currentEmploymentStartDate: "2021-02-01",
                regularizationDate: "2021-08-01", rowVersion: created.RowVersion));
        updatedResponse.EnsureSuccessStatusCode();
        var updated = (await updatedResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal("/photos/api-juan-new.png", updated.ProfilePhoto);
        Assert.Equal("juan.new@example.com", updated.WorkEmail);
        Assert.Equal("Johnny", updated.PreferredName);
        Assert.Equal(new DateOnly(1990, 5, 6), updated.DateOfBirth);
        Assert.Equal("M", updated.SexCode);
        Assert.Equal("S", updated.CivilStatusCode);
        Assert.Equal("PHL", updated.NationalityCode);
        Assert.NotNull(updated.UpdatedAtUtc);
        Assert.NotNull(updated.UpdatedByUserId);

        var stale = await admin.PutAsJsonAsync($"/api/organization/employees/{created.Id}",
            Payload("API-EMP-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                rowVersion: [1]));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Duplicate numbers are rejected with 409; self-supervision and cycles are 400.
        var duplicate = await admin.PostAsJsonAsync("/api/organization/employees",
            Payload(" api-emp-01 ", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var self = await admin.PutAsJsonAsync($"/api/organization/employees/{created.Id}",
            Payload("API-EMP-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                reportsTo: created.Id, rowVersion: updated.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode);
        var cycleTarget = await CreateEmployeeAsync(admin, Payload("API-CYC-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            reportsTo: manager.Id));
        var cycle = await admin.PutAsJsonAsync($"/api/organization/employees/{manager.Id}",
            Payload("API-MGR-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                reportsTo: cycleTarget.Id, rowVersion: manager.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, cycle.StatusCode);

        var tooLongPhoto = await admin.PostAsJsonAsync("/api/organization/employees",
            Payload("API-LONG-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                profilePhoto: new string('p', 501)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLongPhoto.StatusCode);
        var invalidDates = await admin.PostAsJsonAsync("/api/organization/employees",
            Payload("API-DATE-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                originalHireDate: "2021-01-01", currentEmploymentStartDate: "2020-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, invalidDates.StatusCode);

        // Archive auditing, read-only behavior, stale archive and archive query flags.
        var archiveResponse = await admin.PostAsJsonAsync($"/api/organization/employees/{created.Id}/archive",
            new { rowVersion = updated.RowVersion });
        archiveResponse.EnsureSuccessStatusCode();
        var archived = (await archiveResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.True(archived.IsArchived);
        Assert.NotNull(archived.ArchivedAtUtc);
        Assert.NotNull(archived.ArchivedByUserId);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(
            $"/api/organization/employees/{created.Id}",
            Payload("API-EMP-01", OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                rowVersion: archived.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{created.Id}/archive",
            new { rowVersion = archived.RowVersion })).StatusCode);

        var withoutArchived = (await admin.GetFromJsonAsync<EmployeeResponse[]>(
            "/api/organization/employees"))!;
        Assert.DoesNotContain(withoutArchived, e => e.Id == created.Id);
        var withArchived = (await admin.GetFromJsonAsync<EmployeeResponse[]>(
            "/api/organization/employees?includeArchived=true"))!;
        Assert.Contains(withArchived, e => e.Id == created.Id && e.IsArchived);

        var archivedOnly = (await admin.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?archivedOnly=true&search={Uri.EscapeDataString("API-EMP-01")}"))!;
        Assert.Equal(created.Id, Assert.Single(archivedOnly.Items).Id);
        var defaultSearch = (await admin.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("API-EMP-01")}"))!;
        Assert.Equal(0, defaultSearch.Total);
        var includedSearch = (await admin.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?includeArchived=true&search={Uri.EscapeDataString("API-EMP-01")}"))!;
        Assert.Equal(created.Id, Assert.Single(includedSearch.Items).Id);

        var second = await CreateEmployeeAsync(admin, Payload("API-ARCH-02",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{second.Id}/archive", new { rowVersion = new byte[] { 1 } })).StatusCode);
    }

    [Fact]
    public async Task ScopedReadersAndPermissionBoundariesAreEnforcedOverHttp()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readId = permissions.Single(p => p.Code == "employees.read").Id;
        var manageId = permissions.Single(p => p.Code == "employees.manage").Id;
        var privateId = permissions.Single(p => p.Code == "employees.private").Id;

        var manager = await CreateEmployeeAsync(admin, Payload("API-SCOPE-M",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Mina", lastName: "Manager", dateOfBirth: "1985-02-03",
            sexCode: "F", civilStatusCode: "M", nationalityCode: "PHL",
            workEmail: "mina@example.com", profilePhoto: "/photos/mina.png"));
        var report = await CreateEmployeeAsync(admin, Payload("API-SCOPE-R",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            reportsTo: manager.Id, firstName: "Rico", lastName: "Report",
            dateOfBirth: "1991-04-05", sexCode: "M", civilStatusCode: "S",
            nationalityCode: "PHL", workEmail: "rico@example.com", profilePhoto: "/photos/rico.png"));
        var peer = await CreateEmployeeAsync(admin, Payload("API-SCOPE-P",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Pia", lastName: "Peer", dateOfBirth: "1992-06-07",
            workEmail: "pia@example.com", profilePhoto: "/photos/pia.png"));
        var colleague = await CreateEmployeeAsync(admin, Payload("API-SCOPE-D",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Cora", lastName: "Colleague", dateOfBirth: "1993-08-09",
            workEmail: "cora@example.com", profilePhoto: "/photos/cora.png"));

        var adminDetail = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{report.Id}"))!;
        Assert.Equal(new DateOnly(1991, 4, 5), adminDetail.DateOfBirth);
        Assert.Equal("M", adminDetail.SexCode);
        Assert.Equal("/photos/rico.png", adminDetail.ProfilePhoto);

        // Team-scoped reader sees own employee and direct reports only.
        var teamUser = await CreateUserAsync(admin, "teamreader", manager.Id);
        var teamRole = await CreateRoleAsync(admin, "EmployeeTeamReader", readId);
        await AssignRoleAsync(admin, teamUser, teamRole.Id, new { scopeType = ScopeType.Team });
        using var teamClient = CreateBrowserClient();
        await LoginAsync(teamClient, "teamreader", password);

        var teamDirectory = (await teamClient.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("API-SCOPE")}"))!;
        Assert.Equal(2, teamDirectory.Total);
        Assert.Equal(new[] { "API-SCOPE-M", "API-SCOPE-R" },
            teamDirectory.Items.Select(e => e.EmployeeNumber).OrderBy(n => n).ToArray());
        Assert.All(teamDirectory.Items, e =>
        {
            Assert.Null(e.DateOfBirth);
            Assert.Null(e.SexCode);
            Assert.Null(e.CivilStatusCode);
            Assert.Null(e.NationalityCode);
            Assert.NotNull(e.ProfilePhoto);
        });
        var teamLegacy = (await teamClient.GetFromJsonAsync<EmployeeResponse[]>(
            "/api/organization/employees"))!;
        Assert.Equal(new[] { "API-SCOPE-M", "API-SCOPE-R" },
            teamLegacy.Select(e => e.EmployeeNumber).OrderBy(n => n).ToArray());
        Assert.Null(teamLegacy.Single(e => e.Id == report.Id).DateOfBirth);
        Assert.Equal(HttpStatusCode.OK,
            (await teamClient.GetAsync($"/api/organization/employees/{report.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await teamClient.GetAsync($"/api/organization/employees/{peer.Id}")).StatusCode);
        Assert.Equal(0, (await teamClient.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("API-SCOPE-P")}"))!.Total);
        Assert.Equal(HttpStatusCode.Forbidden, (await teamClient.PostAsJsonAsync(
            "/api/organization/employees",
            Payload("API-DENIED-T", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId))).StatusCode);

        // Department-scoped reader sees only employees in granted departments.
        var departmentUser = await CreateUserAsync(admin, "deptreader", colleague.Id);
        var departmentRole = await CreateRoleAsync(admin, "EmployeeDeptReader", readId);
        await AssignRoleAsync(admin, departmentUser, departmentRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        using var departmentClient = CreateBrowserClient();
        await LoginAsync(departmentClient, "deptreader", password);

        var departmentDirectory = (await departmentClient.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("API-SCOPE")}"))!;
        Assert.Equal(2, departmentDirectory.Total);
        Assert.Equal(new[] { "API-SCOPE-D", "API-SCOPE-M" },
            departmentDirectory.Items.Select(e => e.EmployeeNumber).OrderBy(n => n).ToArray());
        Assert.Equal(HttpStatusCode.OK,
            (await departmentClient.GetAsync($"/api/organization/employees/{manager.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await departmentClient.GetAsync($"/api/organization/employees/{report.Id}")).StatusCode);

        // Global reader without employees.private sees all records without private legacy fields.
        var globalUser = await CreateUserAsync(admin, "globalreader", peer.Id);
        var globalRole = await CreateRoleAsync(admin, "EmployeeGlobalReader", readId);
        await AssignRoleAsync(admin, globalUser, globalRole.Id, new { scopeType = ScopeType.Organization });
        using var globalClient = CreateBrowserClient();
        await LoginAsync(globalClient, "globalreader", password);

        var globalDirectory = (await globalClient.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("API-SCOPE")}"))!;
        Assert.Equal(4, globalDirectory.Total);
        Assert.All(globalDirectory.Items, e =>
        {
            Assert.Null(e.DateOfBirth);
            Assert.Null(e.SexCode);
            Assert.Null(e.CivilStatusCode);
            Assert.Null(e.NationalityCode);
            Assert.NotNull(e.ProfilePhoto);
        });
        var globalDetail = (await globalClient.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{report.Id}"))!;
        Assert.Null(globalDetail.DateOfBirth);
        Assert.Null(globalDetail.SexCode);
        Assert.Null(globalDetail.CivilStatusCode);
        Assert.Null(globalDetail.NationalityCode);
        Assert.Equal("/photos/rico.png", globalDetail.ProfilePhoto);
        Assert.Equal("rico@example.com", globalDetail.WorkEmail);
        Assert.Equal("Mina Manager", globalDetail.SupervisorName);

        // Scoped write grants do not emit the global permission claims required for writes.
        var scopedWriter = await CreateUserAsync(admin, "scopedwriter", colleague.Id);
        var scopedWriterRole = await CreateRoleAsync(admin, "ScopedEmployeeWriter", readId, manageId, privateId);
        await AssignRoleAsync(admin, scopedWriter, scopedWriterRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        using var scopedWriterClient = CreateBrowserClient();
        await LoginAsync(scopedWriterClient, "scopedwriter", password);
        Assert.Equal(HttpStatusCode.OK,
            (await scopedWriterClient.GetAsync($"/api/organization/employees/{manager.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scopedWriterClient.PostAsJsonAsync(
            "/api/organization/employees",
            Payload("API-DENIED-W", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scopedWriterClient.PutAsJsonAsync(
            $"/api/organization/employees/{manager.Id}",
            Payload("API-SCOPE-M", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId, rowVersion: manager.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scopedWriterClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/archive",
            new { rowVersion = manager.RowVersion })).StatusCode);

        // Unauthenticated and unprivileged callers are denied.
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/organization/employees")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/organization/employees/directory")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync($"/api/organization/employees/{manager.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(
            "/api/organization/employees",
            Payload("API-DENIED-A", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId))).StatusCode);

        var plainUser = await CreateUserAsync(admin, "plainuser");
        using var plainClient = CreateBrowserClient();
        await LoginAsync(plainClient, "plainuser", password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await plainClient.GetAsync("/api/organization/employees/directory")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await plainClient.GetAsync($"/api/organization/employees/{manager.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plainClient.PostAsJsonAsync(
            "/api/organization/employees",
            Payload("API-DENIED-P", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId))).StatusCode);
    }

    [Fact]
    public async Task CompletenessReflectsApplicableSectionsAndPrivatePermission()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readId = permissions.Single(p => p.Code == "employees.read").Id;

        var employee = await CreateEmployeeAsync(admin, Payload("API-COMP-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId));

        var initial = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(
            $"/api/organization/employees/{employee.Id}/completeness"))!;
        Assert.True(initial.PrivateAccess);
        Assert.Contains(initial.Sections, s => s.Key == "employment" && s.IsComplete);
        Assert.Contains(initial.Sections, s => s.Key == "personal" && !s.IsComplete);
        Assert.True(initial.Percentage < 100);

        // Add personal & contact information and verify completeness increases.
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/personal-information",
            new { birthDate = "1995-05-10", sexCode = "M" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/contact-information",
            new { mobileNumber = "+639171234567" })).StatusCode);

        var updated = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(
            $"/api/organization/employees/{employee.Id}/completeness"))!;
        Assert.True(updated.Percentage > initial.Percentage);

        // A reader without employees.private only sees non-private employment completeness.
        var readOnlyUser = await CreateUserAsync(admin, "compreader");
        var readOnlyRole = await CreateRoleAsync(admin, "EmployeeReadOnly", readId);
        await AssignRoleAsync(admin, readOnlyUser, readOnlyRole.Id,
            new { scopeType = ScopeType.Organization });
        using var readOnlyClient = CreateBrowserClient();
        await LoginAsync(readOnlyClient, "compreader", password);

        var restricted = (await readOnlyClient.GetFromJsonAsync<EmployeeCompletenessResponse>(
            $"/api/organization/employees/{employee.Id}/completeness"))!;
        Assert.False(restricted.PrivateAccess);
        Assert.Single(restricted.Sections);
        Assert.Equal("employment", restricted.Sections[0].Key);
    }
}
