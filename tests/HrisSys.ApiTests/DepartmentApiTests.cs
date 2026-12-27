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

public sealed class DepartmentApiTests : WebApplicationFactory<Program>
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

    private static object Payload(string code, string name, Guid? parent = null, Guid? head = null,
        bool isActive = true, int sortOrder = 0, byte[]? rowVersion = null) => new
    {
        code, name, description = (string?)null, parentDepartmentId = parent,
        departmentHeadEmployeeId = head, isActive, sortOrder, rowVersion
    };

    [Fact]
    public async Task DepartmentEndpointsEnforceHierarchyConcurrencyAndDependencies()
    {
        using var admin = await StartAsync();
        var departments = (await admin.GetFromJsonAsync<DepartmentResponse[]>("/api/organization/departments"))!;
        Assert.Equal(new[] { "ADMIN", "HR" }, departments.Select(d => d.Code).OrderBy(c => c).ToArray());

        var created = await admin.PostAsJsonAsync("/api/organization/departments", Payload("IT", "Information Technology", sortOrder: 3));
        created.EnsureSuccessStatusCode();
        var it = (await created.Content.ReadFromJsonAsync<DepartmentResponse>())!;
        Assert.Equal("IT", it.Code);

        var duplicate = await admin.PostAsJsonAsync("/api/organization/departments", Payload("it", "Different Name"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var invalidParent = await admin.PostAsJsonAsync("/api/organization/departments", Payload("BAD", "Bad Parent", parent: Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, invalidParent.StatusCode);

        var childResponse = await admin.PostAsJsonAsync("/api/organization/departments",
            Payload("SD", "Software Development", parent: it.Id, sortOrder: 1));
        childResponse.EnsureSuccessStatusCode();
        var child = (await childResponse.Content.ReadFromJsonAsync<DepartmentResponse>())!;

        // A department cannot be moved under its own descendant.
        var cycle = await admin.PutAsJsonAsync($"/api/organization/departments/{it.Id}", Payload("IT", "Information Technology", parent: child.Id, rowVersion: it.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, cycle.StatusCode);

        // Stale row versions are rejected.
        var stale = await admin.PutAsJsonAsync($"/api/organization/departments/{it.Id}", Payload("IT", "Information Technology", rowVersion: [1]));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Active child blocks deactivation.
        var blocked = await admin.PutAsJsonAsync($"/api/organization/departments/{it.Id}/status",
            new { isActive = false, rowVersion = it.RowVersion });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var childOff = await admin.PutAsJsonAsync($"/api/organization/departments/{child.Id}/status",
            new { isActive = false, rowVersion = child.RowVersion });
        childOff.EnsureSuccessStatusCode();
        var childInactive = (await childOff.Content.ReadFromJsonAsync<DepartmentResponse>())!;
        var parentOff = await admin.PutAsJsonAsync($"/api/organization/departments/{it.Id}/status",
            new { isActive = false, rowVersion = it.RowVersion });
        parentOff.EnsureSuccessStatusCode();

        var parentInactive = (await parentOff.Content.ReadFromJsonAsync<DepartmentResponse>())!;
        var childOn = await admin.PutAsJsonAsync($"/api/organization/departments/{child.Id}/status",
            new { isActive = true, rowVersion = childInactive.RowVersion });
        Assert.Equal(HttpStatusCode.BadRequest, childOn.StatusCode);

        var parentOn = await admin.PutAsJsonAsync($"/api/organization/departments/{it.Id}/status",
            new { isActive = true, rowVersion = parentInactive.RowVersion });
        parentOn.EnsureSuccessStatusCode();

        // Deleting a department with children is rejected; leaves can be deleted.
        var deleteParent = await admin.DeleteAsync($"/api/organization/departments/{it.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deleteParent.StatusCode);
        var deleteChild = await admin.DeleteAsync($"/api/organization/departments/{child.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteChild.StatusCode);
        var deleteParentAgain = await admin.DeleteAsync($"/api/organization/departments/{it.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteParentAgain.StatusCode);

        var detail = await admin.GetAsync($"/api/organization/departments/{it.Id}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }

    [Fact]
    public async Task DepartmentReadRequiresAuthenticationAndWriteRequiresManagePermission()
    {
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/organization/departments")).StatusCode);

        using var admin = await StartAsync();
        using var member = CreateBrowserClient();
        var create = await admin.PostAsJsonAsync("/api/users", new { username = "Member", password });
        create.EnsureSuccessStatusCode();
        var login = await member.PostAsJsonAsync("/api/users/login", new { username = "member", password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/organization/departments")).StatusCode);
        var write = await member.PostAsJsonAsync("/api/organization/departments", Payload("NOPE", "Not Allowed"));
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }
}
