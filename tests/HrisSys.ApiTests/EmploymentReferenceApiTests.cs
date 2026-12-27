using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Identity.Application.DTOs;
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

public sealed class EmploymentReferenceApiTests : WebApplicationFactory<Program>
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
        var login = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    private static object TypePayload(string code, string name, string? description = null,
        bool isActive = true, int sortOrder = 0, byte[]? rowVersion = null) => new
    {
        code, name, description, isActive, sortOrder, rowVersion
    };

    private static object StatusPayload(string code, string name, string? description = null,
        bool allowsAccess = false, bool isActive = true, int sortOrder = 0, Guid[]? allowedTransitionIds = null,
        byte[]? rowVersion = null) => new
    {
        code, name, description, allowsAccess, isActive, sortOrder,
        allowedTransitionIds = allowedTransitionIds ?? [], rowVersion
    };

    private static object EmployeePayload(string number, Guid departmentId, Guid positionId,
        Guid typeId, Guid statusId) => new
    {
        employeeNumber = number, firstName = "Test", lastName = number, departmentId, positionId,
        employmentTypeId = typeId, employmentStatusId = statusId,
        originalHireDate = "2020-01-01", currentEmploymentStartDate = "2020-01-01"
    };

    [Fact]
    public async Task EmploymentTypeEndpointsEnforceValidationConcurrencyAndReferenceRules()
    {
        using var admin = await StartAsync();
        var types = (await admin.GetFromJsonAsync<EmploymentTypeResponse[]>("/api/organization/employment-types"))!;
        Assert.Equal(new[]
        {
            "PERMANENT", "CONTRACTUAL", "PROBATIONARY", "CASUAL", "JOB-ORDER", "CONTRACT-OF-SERVICE"
        }, types.Select(t => t.Code).ToArray());
        var permanent = types.Single(t => t.Id == OrganizationSeeder.PermanentTypeId);
        Assert.Equal("Permanent", permanent.Name);
        Assert.Equal(1, permanent.ActiveEmployeeCount);
        Assert.Equal(1, permanent.EmployeeCount);

        var detail = await admin.GetFromJsonAsync<EmploymentTypeResponse>(
            $"/api/organization/employment-types/{permanent.Id}");
        Assert.Equal(permanent.Id, detail!.Id);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employment-types/{Guid.NewGuid()}")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            "/api/organization/employment-types", TypePayload("BAD CODE", "Bad Code"))).StatusCode);

        var createdResponse = await admin.PostAsJsonAsync("/api/organization/employment-types",
            TypePayload("part-time", "Part Time", "Reduced hours.", sortOrder: 7));
        createdResponse.EnsureSuccessStatusCode();
        var created = (await createdResponse.Content.ReadFromJsonAsync<EmploymentTypeResponse>())!;
        Assert.Equal("part-time", created.Code);
        Assert.Equal("Part Time", created.Name);
        Assert.Equal(7, created.SortOrder);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            "/api/organization/employment-types", TypePayload("PART-TIME", "Other"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            "/api/organization/employment-types", TypePayload("OTHER", "part time"))).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-types/{created.Id}",
            TypePayload("part-time", "Part Time", rowVersion: [1]))).StatusCode);
        var updatedResponse = await admin.PutAsJsonAsync($"/api/organization/employment-types/{created.Id}",
            TypePayload("PART-TIME", "Part Time", "Hourly work.", sortOrder: 9, rowVersion: created.RowVersion));
        updatedResponse.EnsureSuccessStatusCode();
        var updated = (await updatedResponse.Content.ReadFromJsonAsync<EmploymentTypeResponse>())!;
        Assert.Equal("Hourly work.", updated.Description);

        // An employment type held by an active employee cannot be deactivated or deleted.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-types/{permanent.Id}/status",
            new { isActive = false, rowVersion = permanent.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/employment-types/{permanent.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-types/{created.Id}/status",
            new { isActive = false, rowVersion = new byte[] { 1 } })).StatusCode);
        var offResponse = await admin.PutAsJsonAsync($"/api/organization/employment-types/{created.Id}/status",
            new { isActive = false, rowVersion = updated.RowVersion });
        offResponse.EnsureSuccessStatusCode();
        var off = (await offResponse.Content.ReadFromJsonAsync<EmploymentTypeResponse>())!;
        Assert.False(off.IsActive);
        var onResponse = await admin.PutAsJsonAsync($"/api/organization/employment-types/{created.Id}/status",
            new { isActive = true, rowVersion = off.RowVersion });
        onResponse.EnsureSuccessStatusCode();
        Assert.True((await onResponse.Content.ReadFromJsonAsync<EmploymentTypeResponse>())!.IsActive);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/organization/employment-types/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employment-types/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task EmploymentStatusEndpointsManageTransitionsAndIntegrateWithEmployees()
    {
        using var admin = await StartAsync();
        var statuses = (await admin.GetFromJsonAsync<EmploymentStatusResponse[]>(
            "/api/organization/employment-statuses"))!;
        Assert.Equal(new[]
        {
            "ACTIVE", "INACTIVE", "SUSPENDED", "ON-LEAVE", "RESIGNED", "RETIRED", "TERMINATED", "SEPARATED"
        }, statuses.Select(s => s.Code).ToArray());
        var active = statuses.Single(s => s.Id == OrganizationSeeder.ActiveStatusId);
        Assert.True(active.AllowsAccess);
        Assert.Contains(OrganizationSeeder.ResignedStatusId, active.AllowedTransitionIds);

        var detail = await admin.GetFromJsonAsync<EmploymentStatusResponse>(
            $"/api/organization/employment-statuses/{active.Id}");
        Assert.Equal(active.Id, detail!.Id);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employment-statuses/{Guid.NewGuid()}")).StatusCode);

        var createdResponse = await admin.PostAsJsonAsync("/api/organization/employment-statuses",
            StatusPayload("sabbatical", "Sabbatical", "Approved leave.", allowsAccess: true, sortOrder: 9,
                allowedTransitionIds: [OrganizationSeeder.OnLeaveStatusId, OrganizationSeeder.ActiveStatusId]));
        createdResponse.EnsureSuccessStatusCode();
        var created = (await createdResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;
        Assert.Equal("sabbatical", created.Code);
        Assert.Equal(new[] { OrganizationSeeder.ActiveStatusId, OrganizationSeeder.OnLeaveStatusId },
            created.AllowedTransitionIds);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            "/api/organization/employment-statuses", StatusPayload("SABBATICAL", "Other"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            "/api/organization/employment-statuses", StatusPayload("OTHER", "sabbatical"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            "/api/organization/employment-statuses",
            StatusPayload("UNKNOWN", "Unknown", allowedTransitionIds: [Guid.NewGuid()]))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{created.Id}",
            StatusPayload("sabbatical", "Sabbatical", allowsAccess: true, sortOrder: 9,
                allowedTransitionIds: [created.Id], rowVersion: created.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{created.Id}",
            StatusPayload("sabbatical", "Sabbatical", rowVersion: [1]))).StatusCode);
        var updatedResponse = await admin.PutAsJsonAsync($"/api/organization/employment-statuses/{created.Id}",
            StatusPayload("SABBATICAL", "Sabbatical", "Approved leave.", allowsAccess: true, sortOrder: 10,
                allowedTransitionIds: [OrganizationSeeder.ActiveStatusId], rowVersion: created.RowVersion));
        updatedResponse.EnsureSuccessStatusCode();
        var updated = (await updatedResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;
        Assert.Equal(new[] { OrganizationSeeder.ActiveStatusId }, updated.AllowedTransitionIds);

        // A status used by an active employee cannot be deactivated or deleted.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{active.Id}/status",
            new { isActive = false, rowVersion = active.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/organization/employment-statuses/{active.Id}")).StatusCode);

        var floatingResponse = await admin.PostAsJsonAsync("/api/organization/employment-statuses",
            StatusPayload("FLOATING", "Floating", sortOrder: 11));
        floatingResponse.EnsureSuccessStatusCode();
        var floating = (await floatingResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{floating.Id}/status",
            new { isActive = false, rowVersion = new byte[] { 1 } })).StatusCode);
        var offResponse = await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{floating.Id}/status",
            new { isActive = false, rowVersion = floating.RowVersion });
        offResponse.EnsureSuccessStatusCode();
        var off = (await offResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;
        Assert.False(off.IsActive);
        var onResponse = await admin.PutAsJsonAsync(
            $"/api/organization/employment-statuses/{floating.Id}/status",
            new { isActive = true, rowVersion = off.RowVersion });
        onResponse.EnsureSuccessStatusCode();
        var on = (await onResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;
        Assert.True(on.IsActive);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/organization/employment-statuses/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/organization/employment-statuses/{created.Id}")).StatusCode);

        // Employee records integrate active references and allowed status transitions.
        var typeId = OrganizationSeeder.PermanentTypeId;
        var inactiveTypeResponse = await admin.PostAsJsonAsync("/api/organization/employment-types",
            TypePayload("INACTIVE-TYPE", "Inactive Type", isActive: false, sortOrder: 20));
        inactiveTypeResponse.EnsureSuccessStatusCode();
        var inactiveType = (await inactiveTypeResponse.Content.ReadFromJsonAsync<EmploymentTypeResponse>())!;
        var inactiveStatusResponse = await admin.PostAsJsonAsync("/api/organization/employment-statuses",
            StatusPayload("INACTIVE-STATUS", "Inactive Status", isActive: false, sortOrder: 20));
        inactiveStatusResponse.EnsureSuccessStatusCode();
        var inactiveStatus = (await inactiveStatusResponse.Content.ReadFromJsonAsync<EmploymentStatusResponse>())!;

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("REF-01", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId, inactiveType.Id, active.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("REF-01", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId, typeId, inactiveStatus.Id))).StatusCode);

        var employeeResponse = await admin.PostAsJsonAsync("/api/organization/employees",
            EmployeePayload("REF-01", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId, typeId, active.Id));
        employeeResponse.EnsureSuccessStatusCode();
        var employee = (await employeeResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal("Permanent", employee.EmploymentTypeName);
        Assert.Equal("Active", employee.EmploymentStatusName);

        // Active -> Floating is not an allowed transition.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(
            $"/api/organization/employees/{employee.Id}",
            new
            {
                employeeNumber = "REF-01", firstName = "Test", lastName = "REF-01",
                departmentId = OrganizationSeeder.HrDepartmentId,
                positionId = OrganizationSeeder.HrOfficerPositionId,
                employmentTypeId = typeId, employmentStatusId = floating.Id,
                originalHireDate = "2020-01-01", currentEmploymentStartDate = "2020-01-01",
                rowVersion = employee.RowVersion
            })).StatusCode);

        // Active -> Resigned is allowed.
        var resignedResponse = await admin.PutAsJsonAsync($"/api/organization/employees/{employee.Id}",
            new
            {
                employeeNumber = "REF-01", firstName = "Test", lastName = "REF-01",
                departmentId = OrganizationSeeder.HrDepartmentId,
                positionId = OrganizationSeeder.HrOfficerPositionId,
                employmentTypeId = typeId, employmentStatusId = OrganizationSeeder.ResignedStatusId,
                originalHireDate = "2020-01-01", currentEmploymentStartDate = "2020-01-01",
                rowVersion = employee.RowVersion
            });
        resignedResponse.EnsureSuccessStatusCode();
        var resigned = (await resignedResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal("Resigned", resigned.EmploymentStatusName);

        var refreshedStatuses = (await admin.GetFromJsonAsync<EmploymentStatusResponse[]>(
            "/api/organization/employment-statuses"))!;
        Assert.Equal(1, refreshedStatuses.Single(s => s.Id == OrganizationSeeder.ResignedStatusId).EmployeeCount);
        var refreshedTypes = (await admin.GetFromJsonAsync<EmploymentTypeResponse[]>(
            "/api/organization/employment-types"))!;
        Assert.Equal(2, refreshedTypes.Single(t => t.Id == typeId).EmployeeCount);
    }

    [Fact]
    public async Task EmploymentReferenceEndpointsRequireAuthenticationAndManagePermission()
    {
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/organization/employment-types")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/organization/employment-statuses")).StatusCode);

        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        Assert.Contains(permissions, p => p.Code == "employment.read" && p.IsSystem);
        Assert.Contains(permissions, p => p.Code == "employment.manage" && p.IsSystem);

        using var member = CreateBrowserClient();
        var create = await admin.PostAsJsonAsync("/api/users", new { username = "Member", password });
        create.EnsureSuccessStatusCode();
        var login = await member.PostAsJsonAsync("/api/users/login", new { username = "member", password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.GetAsync("/api/organization/employment-types")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.GetAsync("/api/organization/employment-statuses")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync(
            "/api/organization/employment-types", TypePayload("DENIED", "Denied"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync(
            "/api/organization/employment-statuses", StatusPayload("DENIED", "Denied"))).StatusCode);
    }
}
