using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Identity.Application.DTOs;
using Identity.Application.Services;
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

public sealed class PositionApiTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString());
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
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(identity, new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        var login = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    private static object PositionPayload(string code, string title, string? description = null,
        string? jobLevel = null, string? jobClassification = null, bool isActive = true, byte[]? rowVersion = null) => new
    {
        code, title, description, jobLevel, jobClassification, isActive, rowVersion
    };

    private static object AssignmentPayload(Guid departmentId, Guid positionId, int? headcount = null,
        bool isActive = true, byte[]? rowVersion = null) => new
    {
        departmentId, positionId, authorizedHeadcount = headcount, isActive, rowVersion
    };

    private static object EmployeePayload(string number, Guid departmentId, Guid positionId,
        Guid employmentTypeId, Guid employmentStatusId) => new
    {
        employeeNumber = number, firstName = "Test", lastName = number, departmentId, positionId,
        employmentTypeId, employmentStatusId, originalHireDate = "2020-01-01", currentEmploymentStartDate = "2020-01-01"
    };

    [Fact]
    public async Task PositionAndDepartmentPositionEndpointsEnforceValidationConcurrencyAndUsage()
    {
        using var admin = await StartAsync();
        var positions = (await admin.GetFromJsonAsync<PositionResponse[]>("/api/organization/positions"))!;
        Assert.Equal(2, positions.Length);
        Assert.Contains(positions, p => p.Code == "HR-OFFICER" && p.Title == "HR Officer" && p.DepartmentAssignmentCount == 2);
        var hr = (await admin.GetFromJsonAsync<DepartmentResponse[]>("/api/organization/departments"))!.Single(d => d.Code == "HR");
        var typeId = (await admin.GetFromJsonAsync<DirectoryItem[]>("/api/organization/employment-types"))!.First().Id;
        var statusId = (await admin.GetFromJsonAsync<DirectoryItem[]>("/api/organization/employment-statuses"))!.First().Id;

        var detail = await admin.GetFromJsonAsync<PositionResponse>($"/api/organization/positions/{positions[0].Id}");
        Assert.Equal(positions[0].Id, detail!.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/organization/positions/{Guid.NewGuid()}")).StatusCode);

        var invalid = await admin.PostAsJsonAsync("/api/organization/positions", PositionPayload("BAD CODE", "Bad Code"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var createdResponse = await admin.PostAsJsonAsync("/api/organization/positions",
            PositionPayload("IT-SUPPORT", "IT Support Specialist", jobLevel: "L2", jobClassification: "Technical"));
        createdResponse.EnsureSuccessStatusCode();
        var created = (await createdResponse.Content.ReadFromJsonAsync<PositionResponse>())!;
        Assert.Equal("IT-SUPPORT", created.Code);
        Assert.Equal("L2", created.JobLevel);

        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync("/api/organization/positions", PositionPayload("it-support", "Different"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync("/api/organization/positions", PositionPayload("OTHER", "it support specialist"))).StatusCode);

        var stale = await admin.PutAsJsonAsync($"/api/organization/positions/{created.Id}",
            PositionPayload("IT-SUPPORT", "IT Support Specialist", rowVersion: [1]));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var updatedResponse = await admin.PutAsJsonAsync($"/api/organization/positions/{created.Id}",
            PositionPayload("IT-SUPPORT", "IT Support Lead", jobLevel: "L3", jobClassification: "Technical",
                rowVersion: created.RowVersion));
        updatedResponse.EnsureSuccessStatusCode();
        var updated = (await updatedResponse.Content.ReadFromJsonAsync<PositionResponse>())!;
        Assert.Equal("IT Support Lead", updated.Title);
        Assert.Equal("L3", updated.JobLevel);

        // Assignment validation, duplicate prevention and filtering.
        var badDept = await admin.PostAsJsonAsync("/api/organization/department-positions",
            AssignmentPayload(Guid.NewGuid(), created.Id));
        Assert.Equal(HttpStatusCode.BadRequest, badDept.StatusCode);

        var assignResponse = await admin.PostAsJsonAsync("/api/organization/department-positions",
            AssignmentPayload(hr.Id, created.Id, headcount: 1));
        assignResponse.EnsureSuccessStatusCode();
        var assignment = (await assignResponse.Content.ReadFromJsonAsync<DepartmentPositionResponse>())!;
        Assert.Equal("HR", assignment.DepartmentCode);
        Assert.Equal("IT Support Lead", assignment.PositionTitle);
        Assert.Equal(1, assignment.AuthorizedHeadcount);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/organization/department-positions",
            AssignmentPayload(hr.Id, created.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/organization/department-positions",
            AssignmentPayload(hr.Id, created.Id, headcount: -1))).StatusCode);

        var filtered = (await admin.GetFromJsonAsync<DepartmentPositionResponse[]>(
            $"/api/organization/department-positions?departmentId={hr.Id}&positionId={created.Id}"))!;
        Assert.Single(filtered);
        Assert.Equal(assignment.Id, filtered[0].Id);
        var assignmentDetail = await admin.GetFromJsonAsync<DepartmentPositionResponse>(
            $"/api/organization/department-positions/{assignment.Id}");
        Assert.Equal(assignment.Id, assignmentDetail!.Id);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/department-positions/{Guid.NewGuid()}")).StatusCode);

        // Employee assignment requires an active pair and respects authorized headcount.
        var employeeResponse = await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("IT-01", hr.Id, created.Id, typeId, statusId));
        employeeResponse.EnsureSuccessStatusCode();
        var employee = (await employeeResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("IT-02", hr.Id, created.Id, typeId, statusId))).StatusCode);

        var unassignedPositionResponse = await admin.PostAsJsonAsync("/api/organization/positions",
            PositionPayload("IT-OPS", "IT Operations"));
        unassignedPositionResponse.EnsureSuccessStatusCode();
        var unassignedPosition = (await unassignedPositionResponse.Content.ReadFromJsonAsync<PositionResponse>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("IT-03", hr.Id, unassignedPosition.Id, typeId, statusId))).StatusCode);

        // Stale writes and dependency guards.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/department-positions/{assignment.Id}/status",
            new { isActive = false, rowVersion = new byte[] { 1 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/positions/{created.Id}/status",
            new { isActive = false, rowVersion = new byte[] { 1 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/department-positions/{assignment.Id}/status",
            new { isActive = false, rowVersion = assignment.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/positions/{created.Id}/status",
            new { isActive = false, rowVersion = updated.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/department-positions/{assignment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/positions/{created.Id}")).StatusCode);

        // After archiving the employee, configuration can be switched off but history still prevents deletion.
        var archive = await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/archive",
            new { rowVersion = employee.RowVersion });
        archive.EnsureSuccessStatusCode();
        var offAssignmentResponse = await admin.PutAsJsonAsync(
            $"/api/organization/department-positions/{assignment.Id}/status",
            new { isActive = false, rowVersion = assignment.RowVersion });
        offAssignmentResponse.EnsureSuccessStatusCode();
        var offAssignment = (await offAssignmentResponse.Content.ReadFromJsonAsync<DepartmentPositionResponse>())!;
        Assert.False(offAssignment.IsActive);
        var offPositionResponse = await admin.PutAsJsonAsync(
            $"/api/organization/positions/{created.Id}/status",
            new { isActive = false, rowVersion = updated.RowVersion });
        offPositionResponse.EnsureSuccessStatusCode();
        var offPosition = (await offPositionResponse.Content.ReadFromJsonAsync<PositionResponse>())!;
        Assert.False(offPosition.IsActive);

        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/department-positions/{assignment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/positions/{created.Id}")).StatusCode);

        // Unreferenced assignments and positions can be deleted.
        var assignUnused = await admin.PostAsJsonAsync("/api/organization/department-positions",
            AssignmentPayload(hr.Id, unassignedPosition.Id));
        assignUnused.EnsureSuccessStatusCode();
        var unusedAssignment = (await assignUnused.Content.ReadFromJsonAsync<DepartmentPositionResponse>())!;
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/organization/department-positions/{unusedAssignment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/organization/positions/{unassignedPosition.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/positions/{unassignedPosition.Id}")).StatusCode);
    }

    [Fact]
    public async Task PositionReadRequiresAuthenticationAndWriteRequiresManagePermission()
    {
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/organization/positions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/organization/department-positions")).StatusCode);

        using var admin = await StartAsync();
        using var member = CreateBrowserClient();
        var create = await admin.PostAsJsonAsync("/api/users", new { username = "Member", password });
        create.EnsureSuccessStatusCode();
        var login = await member.PostAsJsonAsync("/api/users/login", new { username = "member", password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/organization/positions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/organization/department-positions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.PostAsJsonAsync("/api/organization/positions", PositionPayload("NOPE", "Not Allowed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.PostAsJsonAsync("/api/organization/department-positions",
                AssignmentPayload(Guid.NewGuid(), Guid.NewGuid()))).StatusCode);
    }
}
