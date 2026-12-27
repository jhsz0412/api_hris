using System.Globalization;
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
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class EmployeeMovementApiTests : WebApplicationFactory<Program>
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
        string? lastName = null,
        string currentEmploymentStartDate = "2020-01-01") => new
    {
        employeeNumber = number,
        firstName = firstName ?? "Test",
        lastName = lastName ?? "Employee",
        departmentId,
        positionId,
        reportsToEmployeeId = reportsTo,
        employmentTypeId = employmentTypeId ?? OrganizationSeeder.PermanentTypeId,
        employmentStatusId = employmentStatusId ?? OrganizationSeeder.ActiveStatusId,
        originalHireDate = "2020-01-01",
        currentEmploymentStartDate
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

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static object AssignmentPayload(
        Guid departmentId, Guid positionId, Guid employmentTypeId, Guid? supervisorId,
        DateOnly effectiveFrom, string reason, byte[]? rowVersion, Guid? personnelActionId = null) => new
    {
        departmentId,
        positionId,
        supervisorEmployeeId = supervisorId,
        employmentTypeId,
        effectiveFrom = Iso(effectiveFrom),
        reason,
        personnelActionId,
        rowVersion
    };

    private static object StatusPayload(Guid employmentStatusId, DateOnly effectiveDate, string reason,
        byte[]? rowVersion, Guid? personnelActionId = null) => new
    {
        employmentStatusId,
        effectiveDate = Iso(effectiveDate),
        reason,
        personnelActionId,
        rowVersion
    };

    [Fact]
    public async Task AssignmentAndStatusEndpointsUpdateEmployeeAndExposeHistory()
    {
        using var admin = await StartAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var assignmentDate = today.AddDays(-2);
        var statusDate = today.AddDays(-1);

        var seededAssignments = (await admin.GetFromJsonAsync<EmployeeAssignmentResponse[]>(
            $"/api/organization/employees/{OrganizationSeeder.DefaultEmployeeId}/assignments"))!;
        var seededAssignment = Assert.Single(seededAssignments);
        Assert.True(seededAssignment.IsCurrent);
        Assert.Equal(new DateOnly(2020, 1, 1), seededAssignment.EffectiveFrom);
        Assert.Equal("Administration", seededAssignment.DepartmentName);
        Assert.Equal("Manager", seededAssignment.PositionName);
        Assert.Equal("Permanent", seededAssignment.EmploymentTypeName);
        var seededHistory = await admin.GetFromJsonAsync<EmployeeEmploymentHistoryResponse[]>(
            $"/api/organization/employees/{OrganizationSeeder.DefaultEmployeeId}/employment-history");
        var seededStatus = Assert.Single(seededHistory!);
        Assert.Equal("Active", seededStatus.NewStatusName);
        Assert.Null(seededStatus.PreviousStatusId);

        var manager = await CreateEmployeeAsync(admin, Payload("API-MOVE-MGR",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Mina", lastName: "Manager"));
        var employee = await CreateEmployeeAsync(admin, Payload("API-MOVE-01",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Alex", lastName: "Worker", currentEmploymentStartDate: "2021-01-01"));

        var initialAssignments = (await admin.GetFromJsonAsync<EmployeeAssignmentResponse[]>(
            $"/api/organization/employees/{employee.Id}/assignments"))!;
        var initialAssignment = Assert.Single(initialAssignments);
        Assert.True(initialAssignment.IsCurrent);
        Assert.Equal(OrganizationSeeder.HrDepartmentId, initialAssignment.DepartmentId);
        Assert.Equal("Human Resources", initialAssignment.DepartmentName);
        Assert.Equal("HR Officer", initialAssignment.PositionName);
        Assert.Equal("Initial employment assignment.", initialAssignment.Reason);
        Assert.Equal(new DateOnly(2021, 1, 1), initialAssignment.EffectiveFrom);

        var personnelAction = Guid.NewGuid();
        var move = await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, manager.Id, assignmentDate,
                "Transfer to Administration.", employee.RowVersion, personnelAction));
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        var moved = (await move.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, moved.DepartmentId);
        Assert.Equal("Administration", moved.DepartmentName);
        Assert.Equal(OrganizationSeeder.ManagerPositionId, moved.PositionId);
        Assert.Equal("Manager", moved.PositionName);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, moved.EmploymentTypeId);
        Assert.Equal("Contractual", moved.EmploymentTypeName);
        Assert.Equal(manager.Id, moved.ReportsToEmployeeId);
        Assert.Equal("Mina Manager", moved.SupervisorName);

        var assignmentsAfterMove = (await admin.GetFromJsonAsync<EmployeeAssignmentResponse[]>(
            $"/api/organization/employees/{employee.Id}/assignments"))!;
        Assert.Equal(2, assignmentsAfterMove.Length);
        var current = assignmentsAfterMove[0];
        Assert.True(current.IsCurrent);
        Assert.Equal(assignmentDate, current.EffectiveFrom);
        Assert.Null(current.EffectiveTo);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, current.DepartmentId);
        Assert.Equal("Administration", current.DepartmentName);
        Assert.Equal(OrganizationSeeder.ManagerPositionId, current.PositionId);
        Assert.Equal("Manager", current.PositionName);
        Assert.Equal(manager.Id, current.SupervisorEmployeeId);
        Assert.Equal("Mina Manager", current.SupervisorName);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, current.EmploymentTypeId);
        Assert.Equal("Contractual", current.EmploymentTypeName);
        Assert.Equal("Transfer to Administration.", current.Reason);
        Assert.Equal(personnelAction, current.PersonnelActionId);
        Assert.NotNull(current.ChangedByUserId);
        Assert.NotEqual(default, current.CreatedAtUtc);
        var previous = assignmentsAfterMove[1];
        Assert.False(previous.IsCurrent);
        Assert.Equal(new DateOnly(2021, 1, 1), previous.EffectiveFrom);
        Assert.Equal(assignmentDate.AddDays(-1), previous.EffectiveTo);
        Assert.Equal("Initial employment assignment.", previous.Reason);
        Assert.Equal(OrganizationSeeder.HrDepartmentId, previous.DepartmentId);

        var statusPersonnelAction = Guid.NewGuid();
        var statusResponse = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, statusDate, "Approved leave.",
                moved.RowVersion, statusPersonnelAction));
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var statusChanged = (await statusResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, statusChanged.EmploymentStatusId);
        Assert.Equal("On Leave", statusChanged.EmploymentStatusName);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, statusChanged.DepartmentId);

        var history = (await admin.GetFromJsonAsync<EmployeeEmploymentHistoryResponse[]>(
            $"/api/organization/employees/{employee.Id}/employment-history"))!;
        Assert.Equal(2, history.Length);
        var leave = history[0];
        Assert.Equal(OrganizationSeeder.ActiveStatusId, leave.PreviousStatusId);
        Assert.Equal("Active", leave.PreviousStatusName);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, leave.NewStatusId);
        Assert.Equal("On Leave", leave.NewStatusName);
        Assert.Equal(statusDate, leave.EffectiveDate);
        Assert.Equal("Approved leave.", leave.Reason);
        Assert.Equal(statusPersonnelAction, leave.PersonnelActionId);
        Assert.NotNull(leave.ChangedByUserId);
        Assert.NotEqual(default, leave.CreatedAtUtc);
        var initialStatus = history[1];
        Assert.Null(initialStatus.PreviousStatusId);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, initialStatus.NewStatusId);
        Assert.Equal("Initial employment status.", initialStatus.Reason);

        var detail = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{employee.Id}"))!;
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, detail.DepartmentId);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, detail.EmploymentStatusId);
        Assert.Equal("On Leave", detail.EmploymentStatusName);
        Assert.Equal(manager.Id, detail.ReportsToEmployeeId);

        // Validation, transition, archive, stale-version and missing-employee mappings.
        var noChange = await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, manager.Id, today,
                "No change.", statusChanged.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, noChange.StatusCode);
        var futureAssignment = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, null, today.AddDays(1),
                "Future assignment.", statusChanged.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, futureAssignment.StatusCode);
        var staleAssignment = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, null, today,
                "Stale assignment.", [1]));
        Assert.Equal(HttpStatusCode.Conflict, staleAssignment.StatusCode);

        var sameStatus = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Same status.", statusChanged.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, sameStatus.StatusCode);
        var staleStatus = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/employment-history",
            StatusPayload(OrganizationSeeder.ActiveStatusId, today, "Stale status.", [1]));
        Assert.Equal(HttpStatusCode.Conflict, staleStatus.StatusCode);
        var futureStatus = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/employment-history",
            StatusPayload(OrganizationSeeder.ActiveStatusId, today.AddDays(1),
                "Future status.", statusChanged.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, futureStatus.StatusCode);

        var former = await CreateEmployeeAsync(admin, Payload("API-MOVE-FORMER",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId));
        var resign = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{former.Id}/employment-history",
            StatusPayload(OrganizationSeeder.ResignedStatusId, today, "Resigned.", former.RowVersion));
        Assert.Equal(HttpStatusCode.OK, resign.StatusCode);
        var resigned = (await resign.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        var disallowed = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{former.Id}/employment-history",
            StatusPayload(OrganizationSeeder.ActiveStatusId, today, "Not allowed.", resigned.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, disallowed.StatusCode);

        var archived = await CreateEmployeeAsync(admin, Payload("API-MOVE-ARCH",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId));
        var archive = await admin.PostAsJsonAsync($"/api/organization/employees/{archived.Id}/archive",
            new { rowVersion = archived.RowVersion });
        archive.EnsureSuccessStatusCode();
        var archivedResponse = (await archive.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        var archivedStatus = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{archived.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Archived.", archivedResponse.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, archivedStatus.StatusCode);
        var archivedMove = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{archived.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, today, "Archived.", archivedResponse.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, archivedMove.StatusCode);

        var missing = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employees/{missing}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employees/{missing}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{missing}/assignments",
            AssignmentPayload(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, null, today, "Missing.", archivedResponse.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{employee.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, null, today, "   ", statusChanged.RowVersion))).StatusCode);
    }

    [Fact]
    public async Task MovementEndpointsEnforcePermissionsAndReadScope()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readId = permissions.Single(p => p.Code == "employees.read").Id;
        var historyReadId = permissions.Single(p => p.Code == "employees.history.read").Id;
        var manageId = permissions.Single(p => p.Code == "employees.manage").Id;
        var privateId = permissions.Single(p => p.Code == "employees.private").Id;

        var manager = await CreateEmployeeAsync(admin, Payload("API-MOVE-S-MGR",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Mina", lastName: "Scope"));
        var report = await CreateEmployeeAsync(admin, Payload("API-MOVE-S-REP",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            reportsTo: manager.Id, firstName: "Rico", lastName: "Report"));
        var peer = await CreateEmployeeAsync(admin, Payload("API-MOVE-S-PEER",
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Pia", lastName: "Peer"));
        var colleague = await CreateEmployeeAsync(admin, Payload("API-MOVE-S-COL",
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            firstName: "Cora", lastName: "Colleague"));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Team-scoped read-only user: own record and direct reports are readable; writes are denied.
        var teamUser = await CreateUserAsync(admin, "moveteam", manager.Id);
        var teamRole = await CreateRoleAsync(admin, "MovementTeamReader", readId, historyReadId);
        await AssignRoleAsync(admin, teamUser, teamRole.Id, new { scopeType = ScopeType.Team });
        using var teamClient = CreateBrowserClient();
        await LoginAsync(teamClient, "moveteam", password);
        Assert.Equal(HttpStatusCode.OK,
            (await teamClient.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await teamClient.GetAsync($"/api/organization/employees/{manager.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await teamClient.GetAsync($"/api/organization/employees/{report.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await teamClient.GetAsync($"/api/organization/employees/{report.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await teamClient.GetAsync($"/api/organization/employees/{peer.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await teamClient.GetAsync($"/api/organization/employees/{peer.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teamClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, today, "Denied.", manager.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teamClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Denied.", manager.RowVersion))).StatusCode);

        // Department-scoped reader only reads records in the granted department.
        var departmentUser = await CreateUserAsync(admin, "movedept", colleague.Id);
        var departmentRole = await CreateRoleAsync(admin, "MovementDeptReader", readId, historyReadId);
        await AssignRoleAsync(admin, departmentUser, departmentRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        using var departmentClient = CreateBrowserClient();
        await LoginAsync(departmentClient, "movedept", password);
        Assert.Equal(HttpStatusCode.OK,
            (await departmentClient.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await departmentClient.GetAsync($"/api/organization/employees/{manager.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await departmentClient.GetAsync($"/api/organization/employees/{report.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await departmentClient.GetAsync($"/api/organization/employees/{report.Id}/employment-history")).StatusCode);

        // Global reader without employees.private can read movement history but cannot write.
        var globalUser = await CreateUserAsync(admin, "moveglobal", peer.Id);
        var globalRole = await CreateRoleAsync(admin, "MovementGlobalReader", readId, historyReadId);
        await AssignRoleAsync(admin, globalUser, globalRole.Id, new { scopeType = ScopeType.Organization });
        using var globalClient = CreateBrowserClient();
        await LoginAsync(globalClient, "moveglobal", password);
        Assert.Equal(HttpStatusCode.OK,
            (await globalClient.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await globalClient.GetAsync($"/api/organization/employees/{manager.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await globalClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Denied.", manager.RowVersion))).StatusCode);

        // Scoped write grants do not satisfy global movement write policies.
        var scopedWriter = await CreateUserAsync(admin, "movescopedwriter", colleague.Id);
        var scopedWriterRole = await CreateRoleAsync(admin, "MovementScopedWriter", readId, historyReadId, manageId, privateId);
        await AssignRoleAsync(admin, scopedWriter, scopedWriterRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        using var scopedWriterClient = CreateBrowserClient();
        await LoginAsync(scopedWriterClient, "movescopedwriter", password);
        Assert.Equal(HttpStatusCode.OK,
            (await scopedWriterClient.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scopedWriterClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, today, "Denied.", manager.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scopedWriterClient.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Denied.", manager.RowVersion))).StatusCode);

        // Unauthenticated and unprivileged callers are denied.
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync($"/api/organization/employees/{manager.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/assignments",
            AssignmentPayload(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, today, "Denied.", manager.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(
            $"/api/organization/employees/{manager.Id}/employment-history",
            StatusPayload(OrganizationSeeder.OnLeaveStatusId, today, "Denied.", manager.RowVersion))).StatusCode);

        var plainUser = await CreateUserAsync(admin, "moveplain");
        using var plainClient = CreateBrowserClient();
        await LoginAsync(plainClient, "moveplain", password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await plainClient.GetAsync($"/api/organization/employees/{manager.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await plainClient.GetAsync($"/api/organization/employees/{manager.Id}/employment-history")).StatusCode);
    }
}
