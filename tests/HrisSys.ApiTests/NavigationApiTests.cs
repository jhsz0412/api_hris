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
using Navigation.Application.DTOs;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;
using Onboarding.Infrastructure.Persistence;
using Onboarding.Application;

namespace HrisSys.ApiTests;

public sealed class NavigationApiTests : WebApplicationFactory<Program>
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
            services.RemoveAll<IDbContextOptionsConfiguration<OnboardingDbContext>>();
            services.AddDbContext<OnboardingDbContext>(o => o.UseInMemoryDatabase(database + "-onboarding"));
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
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(identity, new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await new NavigationSeeder(scope.ServiceProvider.GetRequiredService<NavigationDbContext>()).SeedAsync();
        var client = BrowserClient();
        await LoginAsync(client, "administrator", password);
        return client;
    }

    private async Task LoginAsync(HttpClient client, string username, string? secret = null)
    {
        var response = await client.PostAsJsonAsync("/api/users/login", new { username, password = secret ?? password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    private static MenuItemRequest ItemRequest(Guid sectionId, string code, string? route = "/dashboard",
        MenuType menuType = MenuType.InternalLink, string? externalUrl = null, Guid? parentId = null,
        string[]? permissions = null, string icon = "Star", byte[]? rowVersion = null,
        bool isActive = true, bool isVisible = true) =>
        new(code, code, null, sectionId, parentId, icon, route, externalUrl, menuType,
            PermissionMatchMode.Any, permissions ?? [], 10, isActive, isVisible, true, false, rowVersion);

    private async Task<HttpClient> CreateRestrictedReaderAsync(HttpClient admin)
    {
        var user = (await (await admin.PostAsJsonAsync("/api/users", new { username = "navreader", password }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "NavReader" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var permission = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!
            .Single(p => p.Code == "navigation.menus.read");
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = new[] { permission.Id }, role.RowVersion })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = role.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } }
            },
            user.RowVersion
        })).EnsureSuccessStatusCode();
        var reader = BrowserClient();
        await LoginAsync(reader, "navreader");
        return reader;
    }

    [Fact]
    public async Task OnboardingRequiresAuthenticatedCompanyAndAppropriateGrant()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/onboarding/templates")).StatusCode);
        using var admin = await StartAdminAsync();
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
            await new OnboardingSeeder(db).SeedAsync([CompanySecurity.DefaultCompanyId]);
        }
        var templates = await admin.GetFromJsonAsync<TemplateView[]>("/api/onboarding/templates");
        Assert.Single(templates!);
        using var reader = await CreateRestrictedReaderAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/onboarding/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/onboarding/mine")).StatusCode);
        admin.DefaultRequestHeaders.Remove("X-Company-Id");
        admin.DefaultRequestHeaders.Add("X-Company-Id", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/onboarding/templates")).StatusCode);
    }

    [Fact]
    public async Task CareersAndInternalOpportunityRoutesRespectTheirPublicAndStaffBoundaries()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/careers/UNCONFIGURED/jobs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/recruitment/opportunities")).StatusCode);
        for (var attempt = 0; attempt < 5; attempt++)
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.PostAsJsonAsync(
                "/api/careers/UNCONFIGURED/jobs/11111111-1111-1111-1111-111111111111/verify", new { email = "candidate@example.invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await anonymous.PostAsJsonAsync(
            "/api/careers/UNCONFIGURED/jobs/11111111-1111-1111-1111-111111111111/verify", new { email = "candidate@example.invalid" })).StatusCode);
    }

    [Fact]
    public async Task TreeRequiresAuthenticationAndFiltersByEffectivePermissions()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/navigation/tree")).StatusCode);

        using var admin = await StartAdminAsync();
        var adminTree = (await admin.GetFromJsonAsync<NavigationTreeResponse[]>("/api/navigation/tree"))!;
        Assert.Equal(new[] { "workspace", "administration" }, adminTree.Select(s => s.Code));
        var adminWorkspace = adminTree.Single(s => s.Code == "workspace");
        Assert.Equal(new[]
        {
            "dashboard", "organization", "personnel", "employee-relations", "recruitment", "onboarding", "offboarding", "performance", "approvals", "benefits", "overtime", "leave", "scheduling", "employee-self-service", "navigation", "timekeeping"
        }, adminWorkspace.Items.Select(i => i.Code));
        Assert.Equal(new[] { "Organization", "Personnel Management", "Employee Relations", "Recruitment Management", "Onboarding Management", "Offboarding Management", "Performance Management", "Approval Management", "Benefits Management", "Overtime Management", "Leave Management", "Workshift & Schedules", "Employee Self-Service", "Navigation", "Timekeeping" },
            adminWorkspace.Items.Skip(1).Select(i => i.Label));
        Assert.Equal(new[] { "/overtime/overview", "/overtime/requests", "/overtime/verification", "/overtime/policies" },
            adminWorkspace.Items.Single(i => i.Code == "overtime").Children.Select(i => i.Route));
        Assert.Equal(new[] { "organization.departments", "organization.positions", "organization.employees",
            "organization.employment-classifications", "organization.companies" },
            adminWorkspace.Items.Single(i => i.Code == "organization").Children.Select(i => i.Code));
        Assert.Equal(new[] { "personnel.overview", "personnel.contracts", "personnel.movements", "personnel.contract-types", "personnel.history", "personnel.movement-types" },
            adminWorkspace.Items.Single(i => i.Code == "personnel").Children.Select(i => i.Code));
        Assert.Equal(new[] { "employee-relations.references", "employee-relations.policies", "employee-relations.incidents", "employee-relations.cases", "employee-relations.notices", "employee-relations.my-notices", "employee-relations.investigations", "employee-relations.decisions", "employee-relations.actions", "employee-relations.overview", "employee-relations.history" },
            adminWorkspace.Items.Single(i => i.Code == "employee-relations").Children.Select(i => i.Code));
        Assert.Equal(new[] { "approvals.inbox", "approvals.workflows" },
            adminWorkspace.Items.Single(i => i.Code == "approvals").Children.Select(i => i.Code));
        Assert.Equal(new[] { "/recruitment/manpower", "/recruitment/my-manpower", "/recruitment/vacancies", "/recruitment/postings", "/recruitment/pipeline", "/recruitment/interviews", "/recruitment/my-interviews", "/recruitment/assessments", "/recruitment/verifications", "/recruitment/selections", "/recruitment/offers", "/recruitment/candidates", "/recruitment/talent-pool", "/recruitment/opportunities", "/recruitment/my-applications", "/recruitment/settings" },
            adminWorkspace.Items.Single(i => i.Code == "recruitment").Children.Select(item => item.Route));
        Assert.Equal(new[] { "leave.policies", "leave.balances.admin", "leave.administration", "leave.balances",
            "leave.applications" },
            adminWorkspace.Items.Single(i => i.Code == "leave").Children.Select(i => i.Code));
        Assert.Equal(new[] { "leave.calendar", "scheduling.shifts", "scheduling.patterns",
            "scheduling.administration", "scheduling.mine", "scheduling.changes" },
            adminWorkspace.Items.Single(i => i.Code == "scheduling").Children.Select(i => i.Code));
        Assert.Equal(new[] { "timekeeping.overview", "timekeeping.attendance", "timekeeping.applications" },
            adminWorkspace.Items.Single(i => i.Code == "timekeeping").Children.Select(i => i.Code));
        Assert.Contains(adminWorkspace.Items.Single(i => i.Code == "employee-self-service").Children,
            item => item.Code == "timekeeping.applications.mine");
        Assert.Equal(new[] { "navigation.menus" },
            adminWorkspace.Items.Single(i => i.Code == "navigation").Children.Select(i => i.Code));
        Assert.Equal("Approval Inbox",
            adminWorkspace.Items.Single(i => i.Code == "approvals").Children[0].Label);
        var adminGroup = adminTree.Single(s => s.Code == "administration").Items.Single();
        Assert.Equal(MenuType.Group, adminGroup.MenuType);
        Assert.Equal(5, adminGroup.Children.Length);
        Assert.Equal(new[] { "identity.users", "identity.roles", "identity.permissions",
            "identity.service-accounts", "identity.audit" }, adminGroup.Children.Select(i => i.Code));
        Assert.Equal(new[] { "Users", "Roles", "Permission", "Service Accounts", "Audit Log" },
            adminGroup.Children.Select(i => i.Label));
        Assert.All(adminGroup.Children, child => Assert.Equal(MenuType.InternalLink, child.MenuType));

        using var reader = await CreateRestrictedReaderAsync(admin);
        var readerTree = (await reader.GetFromJsonAsync<NavigationTreeResponse[]>("/api/navigation/tree"))!;
        Assert.Equal(new[] { "workspace" }, readerTree.Select(s => s.Code));
        var readerWorkspace = readerTree.Single(s => s.Code == "workspace");
        Assert.Equal(new[] { "dashboard", "navigation" }, readerWorkspace.Items.Select(i => i.Code));
        Assert.Equal(new[] { "navigation.menus" },
            readerWorkspace.Items.Single(i => i.Code == "navigation").Children.Select(i => i.Code));
    }

    [Fact]
    public async Task ReadOnlyNavigationGrantCanInspectButCannotMutateOrAudit()
    {
        using var admin = await StartAdminAsync();
        using var reader = await CreateRestrictedReaderAsync(admin);

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/navigation/sections")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/navigation/items")).StatusCode);
        var options = await reader.GetFromJsonAsync<NavigationOptionsResponse>("/api/navigation/options");
        Assert.NotNull(options);
        Assert.Contains(options!.Permissions, p => p.Code == "navigation.menus.read");
        Assert.Contains(options.Routes, r => r == "/navigation/menus");
        Assert.Contains(options.Roles, r => r.Id == Identity.Application.Services.AdministrationService.AdministratorRoleId);

        var section = (await reader.GetFromJsonAsync<MenuSectionResponse[]>("/api/navigation/sections"))!
            .Single(s => s.Code == "workspace");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reader.PostAsJsonAsync("/api/navigation/sections", new MenuSectionRequest("blocked", "Blocked",
                null, 99, true))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reader.PostAsJsonAsync("/api/navigation/items", ItemRequest(section.Id, "blocked.item"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reader.PostAsJsonAsync("/api/navigation/preview",
                new { roleIds = new[] { Identity.Application.Services.AdministrationService.AdministratorRoleId } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/navigation/audit")).StatusCode);
    }

    [Fact]
    public async Task AdminCanManageSectionsItemsReorderingPreviewAndAudit()
    {
        using var admin = await StartAdminAsync();
        var seededSections = (await admin.GetFromJsonAsync<MenuSectionResponse[]>("/api/navigation/sections"))!;
        Assert.Equal(2, seededSections.Length);
        var seededItems = (await admin.GetFromJsonAsync<MenuItemResponse[]>("/api/navigation/items"))!;
        Assert.Equal(104, seededItems.Length);
        Assert.Contains(seededItems, item => item.Code == "offboarding.overview");
        var initialAudit = await admin.GetFromJsonAsync<NavigationPageResult<NavigationAuditLogResponse>>(
            "/api/navigation/audit");
        Assert.Equal(0, initialAudit!.Total);

        // Create and update a section, including stale version rejection.
        var createSection = await admin.PostAsJsonAsync("/api/navigation/sections",
            new MenuSectionRequest("reports", "Reports", "Reporting pages.", 30, true));
        createSection.EnsureSuccessStatusCode();
        var createdSection = (await createSection.Content.ReadFromJsonAsync<MenuSectionResponse>())!;
        Assert.Equal("reports", createdSection.Code);
        Assert.NotNull(createdSection.RowVersion);
        var updateSection = await admin.PutAsJsonAsync($"/api/navigation/sections/{createdSection.Id}",
            new MenuSectionRequest("reports", "Reports & Analytics", "Reporting pages.", 30, true,
                createdSection.RowVersion));
        updateSection.EnsureSuccessStatusCode();
        var updatedSection = (await updateSection.Content.ReadFromJsonAsync<MenuSectionResponse>())!;
        Assert.Equal("Reports & Analytics", updatedSection.Label);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/navigation/sections/{Guid.NewGuid()}",
            new MenuSectionRequest("missing", "Missing", null, 30, true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/sections",
            new MenuSectionRequest("reports", "Duplicate", null, 40, true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/sections",
            new MenuSectionRequest("Bad Code!", "Invalid", null, 40, true))).StatusCode);

        // Reorder every section and confirm new ordering.
        var allSectionIds = seededSections.Select(s => s.Id).Prepend(createdSection.Id).Reverse().ToArray();
        var reorderSections = await admin.PostAsJsonAsync("/api/navigation/sections/reorder",
            new ReorderSectionsRequest(allSectionIds));
        reorderSections.EnsureSuccessStatusCode();
        var reorderedSections = (await reorderSections.Content.ReadFromJsonAsync<MenuSectionResponse[]>())!;
        Assert.Equal(allSectionIds, reorderedSections.Select(s => s.Id));
        Assert.Equal(new[] { 10, 20, 30 }, reorderedSections.Select(s => s.SortOrder));

        // Create group + child + standalone link.
        var createGroup = await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.group", route: null, menuType: MenuType.Group, icon: "FolderTree"));
        createGroup.EnsureSuccessStatusCode();
        var group = (await createGroup.Content.ReadFromJsonAsync<MenuItemResponse>())!;
        var createChild = await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.custom", route: "/dashboard", parentId: group.Id,
                permissions: ["employees.read"], icon: "BarChart3"));
        createChild.EnsureSuccessStatusCode();
        var child = (await createChild.Content.ReadFromJsonAsync<MenuItemResponse>())!;
        Assert.Equal(group.Id, child.ParentMenuItemId);
        Assert.Equal(new[] { "employees.read" }, child.Permissions);

        // Invalid routes, URLs, permissions, duplicates, and hierarchy cycles.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.badroute", route: "/not-registered"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.badurl", route: null, menuType: MenuType.ExternalLink,
                externalUrl: "javascript:alert(1)"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.badperm", permissions: ["unknown.permission"]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/items",
            ItemRequest(updatedSection.Id, "reports.custom"))).StatusCode);
        var cycleVersion = (await admin.GetFromJsonAsync<MenuItemResponse[]>("/api/navigation/items"))!
            .Single(i => i.Id == group.Id).RowVersion;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/navigation/items/{group.Id}",
            ItemRequest(updatedSection.Id, "reports.group", route: null, menuType: MenuType.Group, parentId: child.Id,
                icon: "FolderTree", rowVersion: cycleVersion))).StatusCode);

        // Update item, stale version, and delete protection for sections with items.
        var updateChild = await admin.PutAsJsonAsync($"/api/navigation/items/{child.Id}",
            ItemRequest(updatedSection.Id, "reports.custom", route: "/dashboard", parentId: group.Id,
                permissions: ["employees.read", "departments.read"], icon: "BarChart3", rowVersion: child.RowVersion));
        updateChild.EnsureSuccessStatusCode();
        var updatedChild = (await updateChild.Content.ReadFromJsonAsync<MenuItemResponse>())!;
        Assert.Equal(new[] { "departments.read", "employees.read" }, updatedChild.Permissions);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/navigation/items/{Guid.NewGuid()}",
            ItemRequest(updatedSection.Id, "reports.missing"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/navigation/sections/{updatedSection.Id}")).StatusCode);

        // System menu protections.
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.DeleteAsync($"/api/navigation/items/{NavigationSeeder.DashboardId}")).StatusCode);
        var dashboard = seededItems.Single(i => i.Id == NavigationSeeder.DashboardId);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/navigation/items/{dashboard.Id}",
            ItemRequest(dashboard.MenuSectionId, dashboard.Code, route: "/dashboard",
                menuType: MenuType.InternalLink, isActive: false, rowVersion: dashboard.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(
            $"/api/navigation/items/{dashboard.Id}",
            ItemRequest(dashboard.MenuSectionId, dashboard.Code, route: "/account",
                rowVersion: dashboard.RowVersion))).StatusCode);

        // Reorder every item while preserving parents.
        var allItems = (await admin.GetFromJsonAsync<MenuItemResponse[]>("/api/navigation/items"))!;
        var positions = allItems.Reverse().Select((item, index) =>
            new MenuItemPositionRequest(item.Id, item.MenuSectionId, item.ParentMenuItemId, (index + 1) * 10)).ToArray();
        var reorderItems = await admin.PostAsJsonAsync("/api/navigation/items/reorder",
            new ReorderMenuItemsRequest(positions));
        reorderItems.EnsureSuccessStatusCode();
        var reorderedItems = (await reorderItems.Content.ReadFromJsonAsync<MenuItemResponse[]>())!;
        Assert.Equal(allItems.Length, reorderedItems.Length);
        Assert.Equal(Enumerable.Range(1, allItems.Length).Select(i => i * 10),
            reorderedItems.Select(i => i.SortOrder));

        // Preview is available for the administrator role (all navigation items visible).
        var options = (await admin.GetFromJsonAsync<NavigationOptionsResponse>("/api/navigation/options"))!;
        var adminRoleId = options.Roles.Single(r => r.Id == Identity.Application.Services.AdministrationService.AdministratorRoleId).Id;
        var previewResponse = await admin.PostAsJsonAsync("/api/navigation/preview",
            new NavigationPreviewRequest([adminRoleId]));
        previewResponse.EnsureSuccessStatusCode();
        var preview = (await previewResponse.Content.ReadFromJsonAsync<NavigationPreviewResponse>())!;
        Assert.Equal(new[] { adminRoleId }, preview.RoleIds);
        Assert.Equal(new[] { "System Administrator" }, preview.Roles);
        Assert.Contains("navigation.menus.read", preview.Permissions);
        Assert.Contains(preview.Sections, s => s.Code == "workspace");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/preview",
            new NavigationPreviewRequest([Guid.NewGuid()]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/navigation/preview",
            new NavigationPreviewRequest([]))).StatusCode);

        // Audit trail contains the mutations and supports filtering/paging.
        var audit = (await admin.GetFromJsonAsync<NavigationPageResult<NavigationAuditLogResponse>>(
            "/api/navigation/audit?page=1&pageSize=5"))!;
        Assert.Equal(5, audit.Items.Length);
        Assert.True(audit.Total > 10);
        var sectionAudit = (await admin.GetFromJsonAsync<NavigationPageResult<NavigationAuditLogResponse>>(
            "/api/navigation/audit?entityType=MenuSection&action=Created&pageSize=100"))!;
        Assert.All(sectionAudit.Items, item => Assert.Equal("MenuSection", item.EntityType));
        Assert.Contains(sectionAudit.Items, item => item.EntityId == createdSection.Id && item.Action == "Created");
        Assert.All(sectionAudit.Items, item => Assert.NotNull(item.NewValues));

        // Delete the custom leaf and empty temp section, then reorder back to original state.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/navigation/items/{child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/navigation/items/{group.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/navigation/sections/{updatedSection.Id}")).StatusCode);
    }
}
