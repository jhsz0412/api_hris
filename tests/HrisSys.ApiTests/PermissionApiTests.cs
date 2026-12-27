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
using Navigation.Application.DTOs;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class PermissionApiTests : WebApplicationFactory<Program>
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
            services.RemoveAll<IDbContextOptionsConfiguration<NavigationDbContext>>();
            services.AddDbContext<NavigationDbContext>(o => o.UseInMemoryDatabase(database + "-navigation"));
        });
    }

    private HttpClient BrowserClient()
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

    private async Task<HttpClient> StartAdminAsync()
    {
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService())
            .SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await new NavigationSeeder(scope.ServiceProvider.GetRequiredService<NavigationDbContext>()).SeedAsync();
        var client = BrowserClient();
        await LoginAsync(client, "administrator");
        return client;
    }

    private async Task LoginAsync(HttpClient client, string username)
    {
        var response = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    [Fact]
    public async Task AdministratorCanCreateUpdateDeactivateAndDeleteCustomPermission()
    {
        using var admin = await StartAdminAsync();

        var createdResponse = await admin.PostAsJsonAsync("/api/permissions", new
        {
            code = "Inventory.Reports.Read",
            name = "Read inventory reports",
            module = "Inventory",
            description = "View report dashboards."
        });
        Assert.Equal(HttpStatusCode.OK, createdResponse.StatusCode);
        var created = (await createdResponse.Content.ReadFromJsonAsync<PermissionResponse>())!;
        Assert.Equal("inventory.reports.read", created.Code);
        Assert.Equal("Inventory", created.Module);
        Assert.True(created.IsActive);
        Assert.False(created.IsSystem);

        var duplicate = await admin.PostAsJsonAsync("/api/permissions", new
        {
            code = "inventory.reports.read",
            name = "Duplicate",
            module = "Inventory"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var invalid = await admin.PostAsJsonAsync("/api/permissions", new
        {
            code = "invalid code",
            name = "Invalid",
            module = "Inventory"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // The creator must be able to assign the custom permission to a role.
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "Report Reader" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = new[] { created.Id }, role.RowVersion })).EnsureSuccessStatusCode();

        var updated = (await (await admin.PutAsJsonAsync($"/api/permissions/{created.Id}", new
        {
            name = "Read inventory reports",
            module = "Inventory",
            description = "Updated description.",
            isActive = false,
            rowVersion = created.RowVersion
        })).Content.ReadFromJsonAsync<PermissionResponse>())!;
        Assert.False(updated.IsActive);
        Assert.Equal("Updated description.", updated.Description);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/permissions/{created.Id}")).StatusCode);

        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = Array.Empty<Guid>(), role.RowVersion })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/permissions/{created.Id}")).StatusCode);

        var permissions = await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions");
        Assert.DoesNotContain(permissions!, p => p.Code == "inventory.reports.read");
    }

    [Fact]
    public async Task SystemPermissionsCannotBeDeactivatedOrDeleted()
    {
        using var admin = await StartAdminAsync();
        var permission = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!
            .Single(p => p.Code == "identity.permissions.read");
        Assert.True(permission.IsSystem);

        var deactivate = await admin.PutAsJsonAsync($"/api/permissions/{permission.Id}", new
        {
            name = permission.Name,
            module = permission.Module,
            description = permission.Description,
            isActive = false,
            rowVersion = permission.RowVersion
        });
        Assert.Equal(HttpStatusCode.Conflict, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/permissions/{permission.Id}")).StatusCode);

        var metadata = await admin.PutAsJsonAsync($"/api/permissions/{permission.Id}", new
        {
            name = "Read permissions",
            module = "Identity",
            description = "Browse permission codes.",
            isActive = true,
            rowVersion = permission.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);
    }

    [Fact]
    public async Task DeleteIsBlockedWhilePermissionIsActiveOrReferencedByNavigation()
    {
        using var admin = await StartAdminAsync();
        var created = (await (await admin.PostAsJsonAsync("/api/permissions", new
        {
            code = "reports.custom.read",
            name = "Custom report access",
            module = "Reporting"
        })).Content.ReadFromJsonAsync<PermissionResponse>())!;

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/permissions/{created.Id}")).StatusCode);

        var sections = (await admin.GetFromJsonAsync<MenuSectionResponse[]>("/api/navigation/sections"))!;
        var section = sections.First();
        var itemResponse = await admin.PostAsJsonAsync("/api/navigation/items", new
        {
            code = "reports.custom",
            label = "Custom report",
            description = (string?)null,
            menuSectionId = section.Id,
            parentMenuItemId = (Guid?)null,
            icon = "Star",
            route = "/dashboard",
            externalUrl = (string?)null,
            menuType = MenuType.InternalLink,
            permissionMatchMode = PermissionMatchMode.Any,
            permissions = new[] { created.Code },
            sortOrder = 50,
            isActive = true,
            isVisible = true,
            isSearchable = true,
            openInNewTab = false
        });
        itemResponse.EnsureSuccessStatusCode();
        var item = (await itemResponse.Content.ReadFromJsonAsync<MenuItemResponse>())!;

        (await admin.PutAsJsonAsync($"/api/permissions/{created.Id}", new
        {
            name = created.Name,
            module = created.Module,
            description = created.Description,
            isActive = false,
            rowVersion = created.RowVersion
        })).EnsureSuccessStatusCode();

        var blocked = await admin.DeleteAsync($"/api/permissions/{created.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("navigation menus", await blocked.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/navigation/items/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/permissions/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task ReadOnlyUserCannotManagePermissions()
    {
        using var admin = await StartAdminAsync();
        var user = (await (await admin.PostAsJsonAsync("/api/users", new { username = "permissionreader", password }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "Permission Reader" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var read = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!
            .Single(p => p.Code == "identity.permissions.read");
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = new[] { read.Id }, role.RowVersion })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = role.Id, scopes = new[] { new { scopeType = Identity.Domain.Entities.ScopeType.Organization } } }
            },
            user.RowVersion
        })).EnsureSuccessStatusCode();

        using var reader = BrowserClient();
        await LoginAsync(reader, "permissionreader");
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/permissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/permissions",
            new { code = "reports.denied", name = "Denied", module = "Reporting" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync($"/api/permissions/{read.Id}",
            new { name = "Denied", module = "Identity", description = (string?)null, isActive = true, rowVersion = read.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync($"/api/permissions/{read.Id}")).StatusCode);
    }
}
