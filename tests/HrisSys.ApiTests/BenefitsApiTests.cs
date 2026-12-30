using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Benefits.Application;
using Benefits.Domain;
using Benefits.Infrastructure;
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
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class BenefitsApiTests : WebApplicationFactory<Program>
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
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<BenefitsDbContext>>();
            services.AddDbContext<BenefitsDbContext>(o => o.UseInMemoryDatabase(database + "-benefits"));
        });
    }

    private HttpClient BrowserClient(Guid? companyId = null)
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

    private async Task<HttpClient> StartAdminAsync()
    {
        using var scope = Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(identity, new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService())
            .GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await new BenefitsSeeder(scope.ServiceProvider.GetRequiredService<BenefitsDbContext>())
            .SeedAsync([Company.DefaultId]);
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

    private async Task<HttpClient> CreateScopedUserAsync(HttpClient admin, string username, Guid? employeeId,
        ScopeType scopeType, params string[] permissionCodes)
    {
        var user = (await (await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = username + "-role" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var allPermissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var ids = allPermissions.Where(p => permissionCodes.Contains(p.Code)).Select(p => p.Id).ToArray();
        Assert.Equal(permissionCodes.Length, ids.Length);
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions", new { ids, role.RowVersion }))
            .EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[] { new { roleId = role.Id, scopes = new[] { new { scopeType, companyId = Company.DefaultId } } } },
            user.RowVersion
        })).EnsureSuccessStatusCode();
        var client = BrowserClient();
        await LoginAsync(client, username);
        return client;
    }

    [Fact]
    public async Task BenefitsCatalogEndpointsEnforceSecurityValidationAndCompanyIsolation()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/providers")).StatusCode);

        using var admin = await StartAdminAsync();
        var seededPlans = (await admin.GetFromJsonAsync<BenefitPlanView[]>("/api/benefits/plans"))!;
        Assert.Single(seededPlans);
        var options = (await admin.GetFromJsonAsync<BenefitPlanOptions>("/api/benefits/plans/options"))!;
        Assert.Equal(BenefitsSeeder.DefaultCategoryCount, options.Categories.Length);
        Assert.Equal(6, options.Types.Length);
        Assert.Single(options.Providers);
        Assert.Equal(11, (await admin.GetFromJsonAsync<BenefitCategoryView[]>("/api/benefits/categories"))!.Length);
        Assert.Single((await admin.GetFromJsonAsync<BenefitProviderView[]>("/api/benefits/providers"))!);

        // Create and update category with stale version rejection
        var categoryResponse = await admin.PostAsJsonAsync("/api/benefits/categories", new
        {
            code = "custom-cat", name = "Custom Category", description = "Company category", sortOrder = 200,
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, categoryResponse.StatusCode);
        var category = (await categoryResponse.Content.ReadFromJsonAsync<BenefitCategoryView>())!;
        Assert.Equal("CUSTOM-CAT", category.Code);
        var stale = await admin.PutAsJsonAsync($"/api/benefits/categories/{category.Id}", new
        {
            code = category.Code, name = "Changed", description = category.Description, sortOrder = 200,
            isActive = true, rowVersion = Convert.ToBase64String([9, 9, 9])
        });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var renamed = await admin.PutAsJsonAsync($"/api/benefits/categories/{category.Id}", new
        {
            code = category.Code, name = "Renamed Category", description = category.Description, sortOrder = 200,
            isActive = true, rowVersion = category.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        // Provider validation and creation
        var badProvider = await admin.PostAsJsonAsync("/api/benefits/providers", new
        {
            code = "BAD", name = "Bad Provider", kind = 1, email = "invalid-email", isActive = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, badProvider.StatusCode);
        var providerResponse = await admin.PostAsJsonAsync("/api/benefits/providers", new
        {
            code = "hmo-two", name = "Second HMO", kind = 1, contactPerson = "Contact", email = "contact@example.com",
            phone = "1234567", address = "Manila", notes = "Note", isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, providerResponse.StatusCode);
        var provider = (await providerResponse.Content.ReadFromJsonAsync<BenefitProviderView>())!;
        Assert.Equal("HMO-TWO", provider.Code);

        var type = (await admin.GetFromJsonAsync<BenefitTypeView[]>("/api/benefits/types"))!
            .Single(x => x.Code == "HMO");
        var categoryOption = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
        var definition = new
        {
            name = "Configured HMO", description = "Test", categoryId = categoryOption.Id, benefitTypeId = type.Id,
            providerId = provider.Id, effectiveFrom = "2026-01-01", effectiveTo = (string?)null,
            coverageAmount = 250000m, coveragePercentage = (decimal?)null,
            employeeContribution = new { type = (int)BenefitContributionType.None, value = 0m },
            employerContribution = new { type = (int)BenefitContributionType.FixedAmount, value = 2000m },
            allowsDependents = true, maxDependents = 2, requiresApproval = true, policyReference = "POL-1",
            notes = "Notes"
        };
        var invalidPlan = await admin.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "BAD-PLAN",
            definition = new
            {
                name = "Invalid plan", categoryId = categoryOption.Id, benefitTypeId = type.Id,
                effectiveFrom = "2026-01-01", coverageAmount = 1000m,
                employeeContribution = new { type = (int)BenefitContributionType.PercentageOfBasicSalary, value = 150m },
                employerContribution = new { type = (int)BenefitContributionType.None, value = 0m }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPlan.StatusCode);

        var planResponse = await admin.PostAsJsonAsync("/api/benefits/plans", new { code = "hmo-plus", definition });
        Assert.Equal(HttpStatusCode.OK, planResponse.StatusCode);
        var plan = (await planResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        Assert.Equal(BenefitPlanStatus.Draft, plan.Status);
        Assert.Equal("HMO-PLUS", plan.Code);

        var publishResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/publish",
            new { rowVersion = plan.RowVersion });
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        plan = (await publishResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        Assert.Equal(BenefitPlanStatus.Published, plan.Status);
        Assert.Equal(1, plan.PublishedRevision);
        var revisions = (await admin.GetFromJsonAsync<BenefitPlanRevisionView[]>(
            $"/api/benefits/plans/{plan.Id}/revisions"))!;
        var revision = Assert.Single(revisions);
        Assert.Equal("Second HMO", revision.ProviderName);
        Assert.Equal("Configured HMO", revision.Definition.Name);

        var deactivateResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/deactivate",
            new { rowVersion = plan.RowVersion });
        Assert.Equal(HttpStatusCode.OK, deactivateResponse.StatusCode);
        plan = (await deactivateResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        Assert.Equal(BenefitPlanStatus.Inactive, plan.Status);

        // Second company and foreign category reference
        var otherCompany = Guid.NewGuid();
        Guid foreignCategoryId;
        await using (var scope = Services.CreateAsyncScope())
        {
            var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = org.BeginSetupScope();
            var company = new Company
            {
                Id = otherCompany, Code = "OTHER", LegalName = "Other Company", DisplayName = "Other Company",
                TimeZone = "Asia/Manila", IsActive = true
            };
            company.Validate();
            org.Companies.Add(company);
            await org.SaveChangesAsync();
            var benefits = scope.ServiceProvider.GetRequiredService<BenefitsDbContext>();
            var foreignCategory = new BenefitCategory(otherCompany, "FOREIGN", "Foreign", null, 1);
            benefits.Categories.Add(foreignCategory);
            await benefits.SaveChangesAsync();
            foreignCategoryId = foreignCategory.Id;
        }

        using var planReader = await CreateScopedUserAsync(admin, "benefits.plan-reader",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.PlansRead);
        Assert.Equal(HttpStatusCode.OK, (await planReader.GetAsync("/api/benefits/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await planReader.GetAsync("/api/benefits/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await planReader.GetAsync("/api/benefits/providers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await planReader.PostAsJsonAsync("/api/benefits/categories",
            new { code = "NO", name = "No", sortOrder = 1, isActive = true })).StatusCode);

        using var providerReader = await CreateScopedUserAsync(admin, "benefits.provider-reader",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.ProvidersRead);
        Assert.Equal(HttpStatusCode.OK, (await providerReader.GetAsync("/api/benefits/providers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await providerReader.GetAsync("/api/benefits/plans")).StatusCode);

        using var hr = await CreateScopedUserAsync(admin, "benefits.hr", OrganizationSeeder.DefaultEmployeeId,
            ScopeType.Organization, BenefitsPermissions.PlansRead, BenefitsPermissions.PlansManage,
            BenefitsPermissions.ProvidersRead, BenefitsPermissions.ProvidersManage);
        hr.DefaultRequestHeaders.Remove("X-Company-Id");
        hr.DefaultRequestHeaders.Add("X-Company-Id", otherCompany.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.GetAsync("/api/benefits/plans")).StatusCode);
        hr.DefaultRequestHeaders.Remove("X-Company-Id");
        hr.DefaultRequestHeaders.Add("X-Company-Id", Company.DefaultId.ToString());

        var foreignDefinition = new
        {
            name = "Foreign reference", categoryId = foreignCategoryId, benefitTypeId = type.Id,
            effectiveFrom = "2026-01-01", coverageAmount = 1000m,
            employeeContribution = new { type = (int)BenefitContributionType.None, value = 0m },
            employerContribution = new { type = (int)BenefitContributionType.None, value = 0m }
        };
        var foreignResponse = await hr.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "FOREIGN-PLAN", definition = foreignDefinition
        });
        Assert.Equal(HttpStatusCode.BadRequest, foreignResponse.StatusCode);
    }
}

