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
        Assert.Equal(BenefitsSeeder.DefaultTypeCount, options.Types.Length);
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

    [Fact]
    public async Task BenefitsEligibilityAndStatutoryMembershipEndpointsEnforceRulesSecurityAndMasking()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/memberships")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/eligibility/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(
            $"/api/benefits/eligibility/employees/{OrganizationSeeder.DefaultEmployeeId}")).StatusCode);

        using var admin = await StartAdminAsync();
        var employeeTwoId = Guid.NewGuid();
        var otherCompany = Guid.NewGuid();
        var foreignEmployeeId = Guid.NewGuid();
        var foreignMembershipId = Guid.NewGuid();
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
            var foreignDepartment = new Department
            {
                Id = Guid.NewGuid(), CompanyId = otherCompany, Code = "FOREIGN", Name = "Foreign Department",
                IsActive = true
            };
            foreignDepartment.Validate();
            org.Departments.Add(foreignDepartment);
            var foreignPosition = new Position
            {
                Id = Guid.NewGuid(), CompanyId = otherCompany, Code = "FOREIGN", Title = "Foreign Position",
                IsActive = true
            };
            foreignPosition.Validate();
            org.Positions.Add(foreignPosition);
            var foreignType = new EmploymentType
            {
                Id = Guid.NewGuid(), CompanyId = otherCompany, Code = "FOREIGN", Name = "Foreign Type",
                IsActive = true
            };
            foreignType.Validate();
            org.EmploymentTypes.Add(foreignType);
            var foreignStatus = new EmploymentStatus
            {
                Id = Guid.NewGuid(), CompanyId = otherCompany, Code = "ACTIVE", Name = "Active", AllowsAccess = true,
                IsActive = true
            };
            foreignStatus.Validate();
            org.EmploymentStatuses.Add(foreignStatus);
            var second = new Employee
            {
                Id = employeeTwoId, CompanyId = Company.DefaultId, EmployeeNumber = "EMP-002", FirstName = "Second",
                LastName = "Employee", DepartmentId = OrganizationSeeder.AdminDepartmentId,
                PositionId = OrganizationSeeder.ManagerPositionId, EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
                EmploymentStatusId = OrganizationSeeder.ActiveStatusId, OriginalHireDate = new DateOnly(2024, 1, 1),
                CurrentEmploymentStartDate = new DateOnly(2024, 1, 1), RegularizationDate = new DateOnly(2024, 7, 1)
            };
            second.Validate();
            org.Employees.Add(second);
            var foreign = new Employee
            {
                Id = foreignEmployeeId, CompanyId = otherCompany, EmployeeNumber = "FRN-001", FirstName = "Foreign",
                LastName = "Employee", DepartmentId = foreignDepartment.Id,
                PositionId = foreignPosition.Id, EmploymentTypeId = foreignType.Id,
                EmploymentStatusId = foreignStatus.Id, OriginalHireDate = new DateOnly(2024, 1, 1),
                CurrentEmploymentStartDate = new DateOnly(2024, 1, 1)
            };
            foreign.Validate();
            org.Employees.Add(foreign);
            var sss = new EmployeeGovernmentIdentification
            {
                EmployeeId = OrganizationSeeder.DefaultEmployeeId, IdType = "SSS", Number = "1234567890"
            };
            sss.Validate();
            org.EmployeeGovernmentIdentifications.Add(sss);
            var secondSss = new EmployeeGovernmentIdentification
            {
                EmployeeId = employeeTwoId, IdType = "SSS", Number = "0987654321"
            };
            secondSss.Validate();
            org.EmployeeGovernmentIdentifications.Add(secondSss);
            var foreignSss = new EmployeeGovernmentIdentification
            {
                CompanyId = otherCompany, EmployeeId = foreignEmployeeId, IdType = "SSS", Number = "1111222333"
            };
            foreignSss.Validate();
            org.EmployeeGovernmentIdentifications.Add(foreignSss);
            await org.SaveChangesAsync();
            var benefits = scope.ServiceProvider.GetRequiredService<BenefitsDbContext>();
            var membership = new BenefitStatutoryMembership(otherCompany, foreignEmployeeId,
                BenefitStatutoryProgram.Sss, foreignSss.Id);
            benefits.StatutoryMemberships.Add(membership);
            await benefits.SaveChangesAsync();
            foreignMembershipId = membership.Id;
        }

        // Configure and publish a plan with eligibility criteria and waiting period.
        var eligibilityOptions = (await admin.GetFromJsonAsync<BenefitDirectoryOptions>(
            "/api/benefits/eligibility/options"))!;
        Assert.Contains(eligibilityOptions.Departments, x => x.Id == OrganizationSeeder.AdminDepartmentId);
        var employees = (await admin.GetFromJsonAsync<BenefitEmployment[]>(
            "/api/benefits/eligibility/employees"))!;
        Assert.Contains(employees, x => x.EmployeeId == OrganizationSeeder.DefaultEmployeeId);
        Assert.DoesNotContain(employees, x => x.EmployeeId == foreignEmployeeId);
        var options = (await admin.GetFromJsonAsync<BenefitPlanOptions>("/api/benefits/plans/options"))!;
        var type = (await admin.GetFromJsonAsync<BenefitTypeView[]>("/api/benefits/types"))!.Single(x => x.Code == "HMO");
        var category = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
        var definition = new
        {
            name = "Eligible HMO", categoryId = category.Id, benefitTypeId = type.Id,
            effectiveFrom = "2026-01-01", coverageAmount = 100000m,
            employeeContribution = new { type = 0, value = 0m },
            employerContribution = new { type = 0, value = 0m },
            allowsDependents = true, maxDependents = 2, requiresApproval = true,
            eligibility = new
            {
                departmentIds = new[] { OrganizationSeeder.AdminDepartmentId },
                positionIds = Array.Empty<Guid>(),
                employmentTypeIds = new[] { OrganizationSeeder.PermanentTypeId },
                employmentStatusIds = new[] { OrganizationSeeder.ActiveStatusId },
                minimumTenureDays = 0, requiresRegularization = false, waitingPeriodDays = 30
            }
        };
        var invalidRules = await admin.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "BAD-ELIGIBILITY",
            definition = new
            {
                name = "Bad eligibility", categoryId = category.Id, benefitTypeId = type.Id,
                effectiveFrom = "2026-01-01", coverageAmount = 1000m,
                employeeContribution = new { type = 0, value = 0m },
                employerContribution = new { type = 0, value = 0m },
                eligibility = new { departmentIds = new[] { Guid.NewGuid() }, minimumTenureDays = 10,
                    requiresRegularization = false, waitingPeriodDays = 5 }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRules.StatusCode);
        var planResponse = await admin.PostAsJsonAsync("/api/benefits/plans", new { code = "ELIG-HMO", definition });
        Assert.Equal(HttpStatusCode.OK, planResponse.StatusCode);
        var plan = (await planResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        Assert.Equal(30, plan.Definition.Eligibility?.WaitingPeriodDays);
        var publishResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/publish",
            new { rowVersion = plan.RowVersion });
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        plan = (await publishResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;

        // Deterministic preview applies criteria, tenure, waiting period, and exceptions.
        var preview = (await admin.GetFromJsonAsync<BenefitEligibilityPreview>(
            $"/api/benefits/plans/{plan.Id}/preview?asOf=2026-06-01"))!;
        Assert.Equal(30, preview.WaitingPeriodDays);
        var previewAdmin = preview.Items.Single(x => x.Employment.EmployeeId == OrganizationSeeder.DefaultEmployeeId);
        Assert.True(previewAdmin.Result.Eligible);
        Assert.Equal(new DateOnly(2026, 1, 1), previewAdmin.Result.EligibleDate);
        Assert.Equal(new DateOnly(2026, 1, 31), previewAdmin.Result.EarliestCoverageDate);
        var earlyPreview = (await admin.GetFromJsonAsync<BenefitEligibilityPreview>(
            $"/api/benefits/plans/{plan.Id}/preview?asOf=2025-12-01"))!;
        Assert.False(earlyPreview.Items.Single(x => x.Employment.EmployeeId == OrganizationSeeder.DefaultEmployeeId)
            .Result.Eligible);

        var denyResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/exceptions", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, exceptionType = (int)BenefitExceptionType.Deny,
            effectiveFrom = "2026-01-01", effectiveTo = (string?)null, reason = "Temporary exclusion", isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, denyResponse.StatusCode);
        var exception = (await denyResponse.Content.ReadFromJsonAsync<BenefitEligibilityExceptionView>())!;
        Assert.Equal("System Administrator", exception.EmployeeName);
        var deniedPreview = (await admin.GetFromJsonAsync<BenefitEligibilityPreview>(
            $"/api/benefits/plans/{plan.Id}/preview?asOf=2026-06-01"))!;
        Assert.False(deniedPreview.Items.Single(x => x.Employment.EmployeeId == OrganizationSeeder.DefaultEmployeeId)
            .Result.Eligible);
        Assert.StartsWith("Deny:", deniedPreview.Items.Single(x =>
            x.Employment.EmployeeId == OrganizationSeeder.DefaultEmployeeId).Result.ExceptionApplied);

        var allowResponse = await admin.PutAsJsonAsync($"/api/benefits/plans/{plan.Id}/exceptions/{exception.Id}", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, exceptionType = (int)BenefitExceptionType.Allow,
            effectiveFrom = "2026-01-01", effectiveTo = (string?)null, reason = "Approved exception", isActive = true,
            rowVersion = exception.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, allowResponse.StatusCode);
        var allowedPreview = (await admin.GetFromJsonAsync<BenefitEligibilityPreview>(
            $"/api/benefits/plans/{plan.Id}/preview?asOf=2026-06-01"))!;
        var allowedAdmin = allowedPreview.Items.Single(x => x.Employment.EmployeeId == OrganizationSeeder.DefaultEmployeeId);
        Assert.True(allowedAdmin.Result.Eligible);
        Assert.Equal(new DateOnly(2026, 1, 1), allowedAdmin.Result.EligibleDate);
        Assert.Equal(new DateOnly(2026, 1, 31), allowedAdmin.Result.EarliestCoverageDate);
        var staleException = await admin.PutAsJsonAsync($"/api/benefits/plans/{plan.Id}/exceptions/{exception.Id}", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, exceptionType = (int)BenefitExceptionType.Allow,
            effectiveFrom = "2026-01-01", effectiveTo = (string?)null, reason = "Stale", isActive = true,
            rowVersion = Convert.ToBase64String([9, 9, 9])
        });
        Assert.Equal(HttpStatusCode.Conflict, staleException.StatusCode);
        var foreignException = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/exceptions", new
        {
            employeeId = foreignEmployeeId, exceptionType = (int)BenefitExceptionType.Allow,
            effectiveFrom = "2026-01-01", effectiveTo = (string?)null, reason = "Foreign", isActive = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, foreignException.StatusCode);
        var exceptions = (await admin.GetFromJsonAsync<BenefitEligibilityExceptionView[]>(
            $"/api/benefits/plans/{plan.Id}/exceptions"))!;
        Assert.Single(exceptions);

        // Discovery for HR and self-service, with own endpoint restricted to own scope.
        var discovered = (await admin.GetFromJsonAsync<BenefitEligiblePlanView[]>(
            $"/api/benefits/eligibility/employees/{OrganizationSeeder.DefaultEmployeeId}"))!;
        Assert.Contains(discovered, x => x.Plan.Id == plan.Id && x.Eligibility.ExceptionApplied is not null);
        using var own = await CreateScopedUserAsync(admin, "benefits.self",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Own, BenefitsPermissions.SelfOwn);
        var ownPlans = (await own.GetFromJsonAsync<BenefitEligiblePlanView[]>("/api/benefits/eligibility/me"))!;
        Assert.Contains(ownPlans, x => x.Plan.Id == plan.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync(
            $"/api/benefits/eligibility/employees/{OrganizationSeeder.DefaultEmployeeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync($"/api/benefits/plans/{plan.Id}/preview")).StatusCode);
        using var employeeReader = await CreateScopedUserAsync(admin, "benefits.employee-reader",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.EmployeesRead);
        Assert.Equal(HttpStatusCode.OK, (await employeeReader.GetAsync(
            $"/api/benefits/eligibility/employees/{OrganizationSeeder.DefaultEmployeeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employeeReader.PostAsJsonAsync(
            $"/api/benefits/plans/{plan.Id}/exceptions", new
            {
                employeeId = employeeTwoId, exceptionType = 1, effectiveFrom = "2026-01-01",
                reason = "No manage permission", isActive = true
            })).StatusCode);

        // Statutory memberships: mask by default, reveal with sensitive permission, metadata verification, duplicates.
        using var membershipManager = await CreateScopedUserAsync(admin, "benefits.membership-manager",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.MembershipsRead,
            BenefitsPermissions.MembershipsManage, BenefitsPermissions.EmployeesRead);
        var createResponse = await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, program = (int)BenefitStatutoryProgram.Sss
        });
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var membershipView = (await createResponse.Content.ReadFromJsonAsync<BenefitStatutoryMembershipView>())!;
        Assert.Equal(BenefitStatutoryProgram.Sss, membershipView.Program);
        Assert.Null(membershipView.GovernmentIdentificationId);
        Assert.Null(membershipView.GovernmentIdNumber);
        Assert.Contains("7890", membershipView.GovernmentIdMasked);
        Assert.DoesNotContain("1234567890", membershipView.GovernmentIdMasked);
        Assert.Equal(HttpStatusCode.Conflict, (await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, program = (int)BenefitStatutoryProgram.Sss
        })).StatusCode);
        var updatedResponse = await membershipManager.PutAsJsonAsync($"/api/benefits/memberships/{membershipView.Id}", new
        {
            verificationStatus = (int)BenefitVerificationStatus.Verified,
            registrationReference = "SSS-REG-001", registrationDate = "2025-02-01",
            rowVersion = membershipView.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        var updated = (await updatedResponse.Content.ReadFromJsonAsync<BenefitStatutoryMembershipView>())!;
        Assert.Equal(BenefitVerificationStatus.Verified, updated.VerificationStatus);
        Assert.NotNull(updated.VerifiedAtUtc);
        Assert.Null(updated.GovernmentIdNumber);
        var staleMembership = await membershipManager.PutAsJsonAsync(
            $"/api/benefits/memberships/{membershipView.Id}", new
            {
                verificationStatus = (int)BenefitVerificationStatus.Pending,
                rowVersion = Convert.ToBase64String([9, 9, 9])
            });
        Assert.Equal(HttpStatusCode.Conflict, staleMembership.StatusCode);
        var eccResponse = await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = employeeTwoId, program = (int)BenefitStatutoryProgram.Ecc
        });
        Assert.Equal(HttpStatusCode.OK, eccResponse.StatusCode);
        var ecc = (await eccResponse.Content.ReadFromJsonAsync<BenefitStatutoryMembershipView>())!;
        Assert.Null(ecc.GovernmentIdNumber);
        Assert.Null(ecc.GovernmentIdMasked);
        Assert.Equal(HttpStatusCode.BadRequest, (await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = foreignEmployeeId, program = (int)BenefitStatutoryProgram.Sss
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = employeeTwoId, program = 99
        })).StatusCode);

        using var sensitiveReader = await CreateScopedUserAsync(admin, "benefits.sensitive",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.MembershipsRead,
            BenefitsPermissions.SensitiveRead);
        var sensitiveList = (await sensitiveReader.GetFromJsonAsync<BenefitStatutoryMembershipView[]>(
            "/api/benefits/memberships"))!;
        var sensitiveAdmin = sensitiveList.Single(x => x.EmployeeId == OrganizationSeeder.DefaultEmployeeId);
        Assert.Null(sensitiveAdmin.GovernmentIdNumber);
        var revealUrl = $"/api/benefits/memberships/{membershipView.Id}/reveal";
        Assert.Equal(HttpStatusCode.Forbidden, (await membershipManager.PostAsJsonAsync(revealUrl, new { })).StatusCode);
        var revealed = await sensitiveReader.PostAsJsonAsync(revealUrl, new { });
        revealed.EnsureSuccessStatusCode();
        Assert.Equal("1234567890", (await revealed.Content.ReadFromJsonAsync<BenefitMembershipReveal>())!.Number);
        Assert.Equal(HttpStatusCode.NotFound,
            (await sensitiveReader.PostAsJsonAsync($"/api/benefits/memberships/{foreignMembershipId}/reveal", new { })).StatusCode);
        await using (var auditScope = Services.CreateAsyncScope())
        {
            var log = auditScope.ServiceProvider.GetRequiredService<BenefitsDbContext>().AuditLogs;
            Assert.True(await log.AnyAsync(entry => entry.Action == "GovernmentIdentificationRevealed" &&
                entry.CompanyId == Company.DefaultId && entry.RecordKey == membershipView.Id.ToString() && entry.Fields == null));
        }
        Assert.Equal(HttpStatusCode.OK, (await membershipManager.GetAsync(
            $"/api/benefits/memberships?employeeId={OrganizationSeeder.DefaultEmployeeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await membershipManager.GetAsync(
            $"/api/benefits/memberships?employeeId={foreignEmployeeId}")).StatusCode);
        Assert.DoesNotContain((await membershipManager.GetFromJsonAsync<BenefitStatutoryMembershipView[]>(
            "/api/benefits/memberships"))!, x => x.Id == foreignMembershipId);
        Assert.Equal(HttpStatusCode.OK, (await membershipManager.PostAsJsonAsync("/api/benefits/memberships", new
        {
            employeeId = employeeTwoId, program = (int)BenefitStatutoryProgram.PhilHealth
        })).StatusCode);
        var ownMemberships = (await own.GetFromJsonAsync<BenefitStatutoryMembershipView[]>(
            "/api/benefits/memberships/me"))!;
        var ownSss = ownMemberships.Single(x => x.Program == BenefitStatutoryProgram.Sss);
        Assert.Null(ownSss.GovernmentIdNumber);
        Assert.Contains("7890", ownSss.GovernmentIdMasked);
        Assert.Equal(HttpStatusCode.Forbidden, (await own.GetAsync("/api/benefits/memberships")).StatusCode);

        membershipManager.DefaultRequestHeaders.Remove("X-Company-Id");
        membershipManager.DefaultRequestHeaders.Add("X-Company-Id", otherCompany.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await membershipManager.GetAsync("/api/benefits/memberships")).StatusCode);
    }

    [Fact]
    public async Task BenefitsEnrollmentEndpointsEnforceEligibilityDependentsStatusesAndIsolation()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/enrollments")).StatusCode);

        using var admin = await StartAdminAsync();
        var dependentIds = new List<Guid>();
        var employeeTwoId = Guid.NewGuid();
        var otherCompany = Guid.NewGuid();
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
            var second = new Employee
            {
                Id = employeeTwoId, CompanyId = Company.DefaultId, EmployeeNumber = "EMP-ENR-002",
                FirstName = "Second", LastName = "Enrollee", DepartmentId = OrganizationSeeder.AdminDepartmentId,
                PositionId = OrganizationSeeder.ManagerPositionId, EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
                EmploymentStatusId = OrganizationSeeder.ActiveStatusId, OriginalHireDate = new DateOnly(2020, 1, 1),
                CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
            };
            second.Validate();
            org.Employees.Add(second);
            foreach (var (name, relationship, sex, birth) in new[]
                     {
                         ("Jane Administrator", "Spouse", "F", new DateOnly(1990, 2, 3)),
                         ("Junior Administrator", "Child", "M", new DateOnly(2015, 5, 6)),
                         ("Little Administrator", "Child", "F", new DateOnly(2018, 7, 8))
                     })
            {
                var member = new EmployeeFamilyMember
                {
                    CompanyId = Company.DefaultId, EmployeeId = OrganizationSeeder.DefaultEmployeeId,
                    FullName = name, Relationship = relationship, SexCode = sex, DateOfBirth = birth,
                    IsDependent = true
                };
                member.Validate();
                org.EmployeeFamilyMembers.Add(member);
                dependentIds.Add(member.Id);
            }
            await org.SaveChangesAsync();
        }

        var options = (await admin.GetFromJsonAsync<BenefitPlanOptions>("/api/benefits/plans/options"))!;
        var type = (await admin.GetFromJsonAsync<BenefitTypeView[]>("/api/benefits/types"))!
            .Single(x => x.Code == "HMO");
        var category = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
        var planResponse = await admin.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "ENROLL-HMO",
            definition = new
            {
                name = "Enrollment HMO", categoryId = category.Id, benefitTypeId = type.Id,
                effectiveFrom = "2026-01-01", coverageAmount = 100000m,
                employeeContribution = new { type = 0, value = 0m },
                employerContribution = new { type = 0, value = 0m },
                allowsDependents = true, maxDependents = 2, requiresApproval = false,
                eligibility = new
                {
                    departmentIds = Array.Empty<Guid>(), positionIds = Array.Empty<Guid>(),
                    employmentTypeIds = Array.Empty<Guid>(), employmentStatusIds = Array.Empty<Guid>(),
                    minimumTenureDays = 0, requiresRegularization = false, waitingPeriodDays = 30
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, planResponse.StatusCode);
        var plan = (await planResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;

        // Draft plans cannot be enrolled.
        var draftEnrollment = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2026-06-01", coverageEndDate = (string?)null, providerReference = (string?)null,
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Conflict, draftEnrollment.StatusCode);

        var publishResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/publish",
            new { rowVersion = plan.RowVersion });
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        plan = (await publishResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;

        var dependents = (await admin.GetFromJsonAsync<BenefitDependent[]>(
            $"/api/benefits/enrollments/dependents/{OrganizationSeeder.DefaultEmployeeId}"))!;
        Assert.Equal(3, dependents.Length);
        Assert.All(dependents, x => Assert.True(x.IsDependent));

        // Waiting period and date validation.
        var tooEarly = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2026-01-15", coverageEndDate = (string?)null, providerReference = (string?)null,
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        var badDates = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2026-06-01", coverageEndDate = "2026-05-01", providerReference = (string?)null,
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDates.StatusCode);

        var createResponse = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2026-06-01", coverageEndDate = (string?)null, providerReference = "PROV-001",
            premiumArrangement = (int)BenefitPremiumArrangement.Shared, employeePremiumAmount = 500m,
            employerPremiumAmount = 1500m,
            dependents = new[]
            {
                new { dependentId = dependentIds[0], additionalPremiumAmount = 250m, documentReference = "DOC-DEP-1" }
            }
        });
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var enrollment = (await createResponse.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        Assert.Equal(BenefitEnrollmentStatus.Pending, enrollment.Status);
        Assert.Equal(plan.PublishedRevision, enrollment.PlanRevisionNumber);
        Assert.Equal("Enrollment HMO", enrollment.PlanName);
        Assert.Equal("System Administrator", enrollment.EmployeeName);
        Assert.Equal("PROV-001", enrollment.ProviderReference);
        Assert.Equal(250m, Assert.Single(enrollment.Dependents).AdditionalPremiumAmount);

        var duplicate = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2026-07-01", coverageEndDate = (string?)null, providerReference = (string?)null,
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Bulk enrollment records per-employee failures without blocking valid employees.
        var bulkResponse = await admin.PostAsJsonAsync("/api/benefits/enrollments/bulk", new
        {
            planId = plan.Id, employeeIds = new[] { employeeTwoId, OrganizationSeeder.DefaultEmployeeId },
            coverageStartDate = "2026-06-01", coverageEndDate = (string?)null, providerReference = "BULK-REF",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m
        });
        Assert.Equal(HttpStatusCode.OK, bulkResponse.StatusCode);
        var bulk = (await bulkResponse.Content.ReadFromJsonAsync<BenefitEnrollmentBulkResult>())!;
        var secondEnrollment = Assert.Single(bulk.Enrolled);
        Assert.Equal(employeeTwoId, secondEnrollment.EmployeeId);
        var bulkFailure = Assert.Single(bulk.Failures);
        Assert.Equal(OrganizationSeeder.DefaultEmployeeId, bulkFailure.EmployeeId);

        // Status transitions and append-only history.
        var invalidSuspend = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{secondEnrollment.Id}/suspend",
            new { rowVersion = secondEnrollment.RowVersion, reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidSuspend.StatusCode);
        var activate = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{secondEnrollment.Id}/activate",
            new { rowVersion = secondEnrollment.RowVersion });
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        secondEnrollment = (await activate.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        Assert.Equal(BenefitEnrollmentStatus.Active, secondEnrollment.Status);
        var suspend = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{secondEnrollment.Id}/suspend",
            new { rowVersion = secondEnrollment.RowVersion, reason = "Pending review" });
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        secondEnrollment = (await suspend.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        var reactivate = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{secondEnrollment.Id}/reactivate",
            new { rowVersion = secondEnrollment.RowVersion });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        secondEnrollment = (await reactivate.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        var terminate = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{secondEnrollment.Id}/terminate",
            new { rowVersion = secondEnrollment.RowVersion, reason = "Separated", effectiveDate = "2026-08-31" });
        Assert.Equal(HttpStatusCode.OK, terminate.StatusCode);
        secondEnrollment = (await terminate.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        Assert.Equal(BenefitEnrollmentStatus.Terminated, secondEnrollment.Status);
        Assert.Equal(new DateOnly(2026, 8, 31), secondEnrollment.CoverageEndDate);
        var history = (await admin.GetFromJsonAsync<BenefitEnrollmentHistoryView[]>(
            $"/api/benefits/enrollments/{secondEnrollment.Id}/history"))!;
        Assert.Equal(["Enrolled", "Activated", "Suspended", "Reactivated", "Terminated"],
            history.Select(x => x.Action).ToArray());
        Assert.Contains(history, x => x.Reason == "Pending review");
        var reviewInput = new BenefitCoverageReviewInput(Guid.NewGuid(), secondEnrollment.RowVersion,
            "Reviewed separation coverage and outstanding requests");
        var reviewPath = $"/api/benefits/coverage-review/{secondEnrollment.Id}/review";
        (await admin.PostAsJsonAsync(reviewPath, reviewInput)).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync(reviewPath, reviewInput)).EnsureSuccessStatusCode();
        var reviewed = (await admin.GetFromJsonAsync<BenefitEnrollmentHistoryView[]>(
            $"/api/benefits/enrollments/{secondEnrollment.Id}/history"))!;
        Assert.Single(reviewed, item => item.Id == reviewInput.OperationId);
        var reviewQueue = (await admin.GetFromJsonAsync<BenefitCoverageReviewView>("/api/benefits/coverage-review?withinDays=90"))!;
        Assert.DoesNotContain(reviewQueue.Coverage, item => item.EnrollmentId == secondEnrollment.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/enrollments/{secondEnrollment.Id}/cancel",
            new { rowVersion = secondEnrollment.RowVersion, reason = "Too late" })).StatusCode);

        // Dependents: duplicate, limit, document-required verification, and premium updates.
        var duplicateDependent = await admin.PostAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents", new
            {
                dependentId = dependentIds[0], additionalPremiumAmount = 0m, documentReference = (string?)null
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicateDependent.StatusCode);
        var invalidCoverage = await admin.PostAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents", new
            {
                dependentId = dependentIds[2], additionalPremiumAmount = 0m, documentReference = (string?)null,
                coverageLimit = 100001m
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCoverage.StatusCode);
        var secondDependentResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents", new
            {
                dependentId = dependentIds[1], additionalPremiumAmount = 100m, documentReference = "DOC-DEP-2",
                coverageStartDate = "2026-06-15", coverageEndDate = "2026-12-31", coverageLimit = 5000m
            });
        Assert.Equal(HttpStatusCode.OK, secondDependentResponse.StatusCode);
        var secondDependent = (await secondDependentResponse.Content
            .ReadFromJsonAsync<BenefitEnrollmentDependentView>())!;
        Assert.Equal(new DateOnly(2026, 6, 15), secondDependent.CoverageStartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), secondDependent.CoverageEndDate);
        Assert.Equal(5000m, secondDependent.CoverageLimit);
        var dependentHistory = (await admin.GetFromJsonAsync<BenefitEnrollmentHistoryView[]>(
            $"/api/benefits/enrollments/{enrollment.Id}/history"))!;
        var addedHistory = Assert.Single(dependentHistory, x => x.Action == "DependentAdded");
        Assert.Contains("2026-06-15", addedHistory.Details);
        Assert.Contains("2026-12-31", addedHistory.Details);
        Assert.Contains("5000", addedHistory.Details);
        var limitDependent = await admin.PostAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents", new
            {
                dependentId = dependentIds[2], additionalPremiumAmount = 0m, documentReference = (string?)null
            });
        Assert.Equal(HttpStatusCode.Conflict, limitDependent.StatusCode);
        var dependent = enrollment.Dependents[0];
        var verifyWithoutDocument = await admin.PutAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents/{dependent.Id}", new
            {
                additionalPremiumAmount = 300m, documentReference = (string?)null,
                verificationStatus = (int)BenefitVerificationStatus.Verified, notes = "Checked", rowVersion = dependent.RowVersion
            });
        Assert.Equal(HttpStatusCode.BadRequest, verifyWithoutDocument.StatusCode);
        var verified = await admin.PutAsJsonAsync(
            $"/api/benefits/enrollments/{enrollment.Id}/dependents/{dependent.Id}", new
            {
                additionalPremiumAmount = 300m, documentReference = "DOC-DEP-1",
                verificationStatus = (int)BenefitVerificationStatus.Verified, notes = "Checked",
                rowVersion = dependent.RowVersion, updateCoverage = true,
                coverageStartDate = "2026-06-15", coverageEndDate = "2026-12-31", coverageLimit = 4000m
            });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var verifiedDependent = (await verified.Content.ReadFromJsonAsync<BenefitEnrollmentDependentView>())!;
        Assert.Equal(300m, verifiedDependent.AdditionalPremiumAmount);
        Assert.Equal(BenefitVerificationStatus.Verified, verifiedDependent.VerificationStatus);
        Assert.NotNull(verifiedDependent.VerifiedAtUtc);
        Assert.Equal(new DateOnly(2026, 6, 15), verifiedDependent.CoverageStartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), verifiedDependent.CoverageEndDate);
        Assert.Equal(4000m, verifiedDependent.CoverageLimit);
        var updatedDependentHistory = (await admin.GetFromJsonAsync<BenefitEnrollmentHistoryView[]>(
            $"/api/benefits/enrollments/{enrollment.Id}/history"))!;
        var updatedHistory = Assert.Single(updatedDependentHistory, x => x.Action == "DependentUpdated");
        Assert.Contains("2026-06-15", updatedHistory.Details);
        Assert.Contains("2026-12-31", updatedHistory.Details);
        Assert.Contains("4000", updatedHistory.Details);

        // Enrollment update with version checks and cancellation of pending enrollment.
        var current = (await admin.GetFromJsonAsync<BenefitEnrollmentView>(
            $"/api/benefits/enrollments/{enrollment.Id}"))!;
        var staleUpdate = await admin.PutAsJsonAsync($"/api/benefits/enrollments/{enrollment.Id}", new
        {
            coverageStartDate = "2026-06-15", coverageEndDate = (string?)null, providerReference = "PROV-002",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1500m, rowVersion = Convert.ToBase64String([9, 9, 9])
        });
        Assert.Equal(HttpStatusCode.Conflict, staleUpdate.StatusCode);
        var updatedResponse = await admin.PutAsJsonAsync($"/api/benefits/enrollments/{enrollment.Id}", new
        {
            coverageStartDate = "2026-06-15", coverageEndDate = (string?)null, providerReference = "PROV-002",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1500m, rowVersion = current.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        enrollment = (await updatedResponse.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        Assert.Equal(new DateOnly(2026, 6, 15), enrollment.CoverageStartDate);
        Assert.Equal(0m, enrollment.EmployeePremiumAmount);
        var cancelled = await admin.PostAsJsonAsync($"/api/benefits/enrollments/{enrollment.Id}/cancel",
            new { rowVersion = enrollment.RowVersion, reason = "Withdrawn" });
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        enrollment = (await cancelled.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;
        Assert.Equal(BenefitEnrollmentStatus.Cancelled, enrollment.Status);

        // RBAC and company isolation.
        using var reader = await CreateScopedUserAsync(admin, "benefits.enrollment-reader",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.EnrollmentsRead);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/benefits/enrollments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = employeeTwoId, planId = plan.Id, coverageStartDate = "2026-06-01",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 0m, dependents = Array.Empty<object>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync(
            $"/api/benefits/enrollments/{Guid.NewGuid()}")).StatusCode);
        var foreignEmployee = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = Guid.NewGuid(), planId = plan.Id, coverageStartDate = "2026-06-01",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 0m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.BadRequest, foreignEmployee.StatusCode);
    }

    [Fact]
    public async Task BenefitClaimsRedactDetailsAndRequireSeparateSettlementPermission()
    {
        using var admin = await StartAdminAsync();
        var options = (await admin.GetFromJsonAsync<BenefitPlanOptions>("/api/benefits/plans/options"))!;
        var type = options.Types.Single(x => x.Code == "ALLOWANCE");
        var category = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
        var planResponse = await admin.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "ASSISTANCE",
            definition = new
            {
                name = "Financial assistance", categoryId = category.Id, benefitTypeId = type.Id,
                effectiveFrom = "2020-01-01", coverageAmount = 1000m,
                employeeContribution = new { type = 0, value = 0m }, employerContribution = new { type = 0, value = 0m },
                requestRules = new { requiresCoverage = false }
            }
        });
        planResponse.EnsureSuccessStatusCode();
        var plan = (await planResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        (await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/publish", new { plan.RowVersion }))
            .EnsureSuccessStatusCode();

        var id = Guid.NewGuid();
        var path = $"/api/benefits/requests/{id}";
        var input = new BenefitRequestInput(OrganizationSeeder.DefaultEmployeeId, plan.Id,
            BenefitRequestKind.FinancialAssistance, DateOnly.FromDateTime(DateTime.UtcNow),
            null, null, null, 300m, "Confidential circumstances", null, null, null, null);
        var created = await admin.PutAsJsonAsync(path + "/draft", input);
        created.EnsureSuccessStatusCode();
        var row = (await created.Content.ReadFromJsonAsync<BenefitRequestView>())!;
        var submission = new BenefitSubmitInput(Guid.NewGuid(), row.RowVersion);
        var first = await admin.PostAsJsonAsync(path + "/submit", submission);
        first.EnsureSuccessStatusCode();
        var replay = await admin.PostAsJsonAsync(path + "/submit", submission);
        replay.EnsureSuccessStatusCode();
        row = (await replay.Content.ReadFromJsonAsync<BenefitRequestView>())!;
        Assert.Equal(BenefitRequestStatus.Submitted, row.Status);

        using var reviewer = await CreateScopedUserAsync(admin, "benefit-claim-reviewer", null, ScopeType.Organization,
            BenefitsPermissions.RequestsRead, BenefitsPermissions.RequestsManage, BenefitsPermissions.SensitiveRead);
        using var finance = await CreateScopedUserAsync(admin, "benefit-claim-finance", null, ScopeType.Organization,
            BenefitsPermissions.RequestsRead, BenefitsPermissions.SettlementManage, BenefitsPermissions.HandoffRead,
            BenefitsPermissions.HandoffManage, BenefitsPermissions.OverviewRead);
        Assert.Null((await finance.GetFromJsonAsync<BenefitRequestView>(path))!.Reason);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.PostAsJsonAsync(path + "/decision",
            new BenefitDecisionInput(BenefitRequestStatus.Approved, 200m, null, row.RowVersion))).StatusCode);
        var approved = await reviewer.PostAsJsonAsync(path + "/decision",
            new BenefitDecisionInput(BenefitRequestStatus.Approved, 200m, "Policy limit", row.RowVersion));
        approved.EnsureSuccessStatusCode();
        row = (await approved.Content.ReadFromJsonAsync<BenefitRequestView>())!;
        Assert.Equal(200m, row.ApprovedAmount);
        Assert.Equal(BenefitSettlementStatus.Pending, row.SettlementStatus);
        Assert.Null(row.SettlementReference);
        var report = (await finance.GetFromJsonAsync<BenefitOverviewView>("/api/benefits/overview"))!;
        Assert.Equal(1, report.ApprovedUnsettled);
        var handoffInput = new BenefitHandoffInput(BenefitHandoffKind.Reimbursement, id);
        var handoffResponse = await finance.PostAsJsonAsync("/api/benefits/handoffs", handoffInput);
        Assert.True(handoffResponse.IsSuccessStatusCode, await handoffResponse.Content.ReadAsStringAsync());
        var handoffId = await handoffResponse.Content.ReadFromJsonAsync<Guid>();
        var repeated = await finance.PostAsJsonAsync("/api/benefits/handoffs", handoffInput);
        repeated.EnsureSuccessStatusCode();
        Assert.Equal(handoffId, await repeated.Content.ReadFromJsonAsync<Guid>());
        Assert.Contains(id.ToString(), await finance.GetStringAsync("/api/benefits/handoffs/export"));
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync("/api/benefits/handoffs")).StatusCode);
        var settlement = new BenefitSettlementInput("FIN-001", row.RowVersion);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync(path + "/settle", settlement)).StatusCode);
        var settled = await finance.PostAsJsonAsync(path + "/settle", settlement);
        settled.EnsureSuccessStatusCode();
        Assert.Equal(BenefitSettlementStatus.Confirmed,
            (await settled.Content.ReadFromJsonAsync<BenefitRequestView>())!.SettlementStatus);
        (await finance.PostAsJsonAsync(path + "/settle", settlement)).EnsureSuccessStatusCode();
        var handoffs = (await finance.GetFromJsonAsync<BenefitHandoffView[]>("/api/benefits/handoffs"))!;
        var handoff = Assert.Single(handoffs);
        Assert.Equal(handoffId, handoff.Id);
        Assert.Equal("Confirmed", handoff.ReconciliationStatus);
        Assert.Equal("FIN-001", handoff.SettlementReference);
        Assert.DoesNotContain(id.ToString(), await finance.GetStringAsync("/api/benefits/handoffs/export"));
        var history = (await finance.GetFromJsonAsync<BenefitRequestEventView[]>(path + "/history"))!;
        Assert.Single(history, entry => entry.Action == "Submitted");
        Assert.Single(history, entry => entry.Action == "Settlement confirmed");

        using var self = await CreateScopedUserAsync(admin, "benefits-self-service", OrganizationSeeder.DefaultEmployeeId,
            ScopeType.Own, BenefitsPermissions.SelfOwn);
        var mine = (await self.GetFromJsonAsync<MyBenefitsView>("/api/benefits/mine"))!;
        Assert.Equal(OrganizationSeeder.DefaultEmployeeId, mine.EmployeeId);
        Assert.Null(Assert.Single(mine.Requests).Reason);
        Assert.Equal(HttpStatusCode.Forbidden, (await self.GetAsync("/api/benefits/requests")).StatusCode);
        var selfId = Guid.NewGuid();
        var selfPath = $"/api/benefits/mine/requests/{selfId}";
        Assert.Equal(HttpStatusCode.NotFound,
            (await self.PutAsJsonAsync(selfPath + "/draft", input with { EmployeeId = Guid.NewGuid() })).StatusCode);
        var draft = await self.PutAsJsonAsync(selfPath + "/draft", input with { EmployeeId = Guid.Empty });
        draft.EnsureSuccessStatusCode();
        var selfRow = (await draft.Content.ReadFromJsonAsync<BenefitRequestView>())!;
        Assert.Equal(OrganizationSeeder.DefaultEmployeeId, selfRow.EmployeeId);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await self.PostAsJsonAsync($"/api/benefits/requests/{selfId}/settle", settlement)).StatusCode);
        var withdrawn = await self.PostAsJsonAsync(selfPath + "/withdraw",
            new { rowVersion = selfRow.RowVersion, reason = "No longer needed" });
        withdrawn.EnsureSuccessStatusCode();
        Assert.Equal(BenefitRequestStatus.Withdrawn,
            (await withdrawn.Content.ReadFromJsonAsync<BenefitRequestView>())!.Status);
    }

    [Fact]
    public async Task BenefitsEntitlementsEnforceLedgerBalancesIdempotencyAndIsolation()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/benefits/entitlements")).StatusCode);

        using var admin = await StartAdminAsync();
        var options = (await admin.GetFromJsonAsync<BenefitPlanOptions>("/api/benefits/plans/options"))!;
        var type = (await admin.GetFromJsonAsync<BenefitTypeView[]>("/api/benefits/types"))!
            .Single(x => x.Code == "ALLOWANCE");
        var category = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
        var planResponse = await admin.PostAsJsonAsync("/api/benefits/plans", new
        {
            code = "ENTITLE-ALLOWANCE",
            definition = new
            {
                name = "Wellness Allowance", categoryId = category.Id, benefitTypeId = type.Id,
                effectiveFrom = "2030-01-01", coverageAmount = 100000m,
                employeeContribution = new { type = 0, value = 0m },
                employerContribution = new { type = 0, value = 0m },
                allowsDependents = false, requiresApproval = false,
                eligibility = new
                {
                    departmentIds = Array.Empty<Guid>(), positionIds = Array.Empty<Guid>(),
                    employmentTypeIds = Array.Empty<Guid>(), employmentStatusIds = Array.Empty<Guid>(),
                    minimumTenureDays = 0, requiresRegularization = false, waitingPeriodDays = 0
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, planResponse.StatusCode);
        var plan = (await planResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;
        var publishResponse = await admin.PostAsJsonAsync($"/api/benefits/plans/{plan.Id}/publish",
            new { rowVersion = plan.RowVersion });
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        plan = (await publishResponse.Content.ReadFromJsonAsync<BenefitPlanView>())!;

        var enrollmentResponse = await admin.PostAsJsonAsync("/api/benefits/enrollments", new
        {
            employeeId = OrganizationSeeder.DefaultEmployeeId, planId = plan.Id,
            coverageStartDate = "2030-01-01", coverageEndDate = "2030-03-31", providerReference = "PROV-ENT",
            premiumArrangement = (int)BenefitPremiumArrangement.EmployerPaid, employeePremiumAmount = 0m,
            employerPremiumAmount = 1000m, dependents = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.OK, enrollmentResponse.StatusCode);
        var enrollment = (await enrollmentResponse.Content.ReadFromJsonAsync<BenefitEnrollmentView>())!;

        var input = new
        {
            enrollmentId = enrollment.Id, code = "wellness-2030", name = "Wellness Allowance",
            unit = (int)BenefitEntitlementUnit.Currency, periodType = (int)BenefitEntitlementPeriodType.Monthly,
            periodAmount = 300m, effectiveFrom = "2030-01-16", effectiveTo = "2030-03-31",
            prorateByDays = true, allowsCarryover = true, maxCarryoverAmount = 200m,
            carryoverExpiryDays = 20, notes = "Monthly allowance"
        };
        var badDates = await admin.PostAsJsonAsync("/api/benefits/entitlements", new
        {
            enrollmentId = enrollment.Id, code = "BAD-DATES", name = "Bad dates",
            unit = (int)BenefitEntitlementUnit.Currency, periodType = (int)BenefitEntitlementPeriodType.Monthly,
            periodAmount = 300m, effectiveFrom = "2029-12-01", effectiveTo = "2030-03-31",
            prorateByDays = true, allowsCarryover = false, maxCarryoverAmount = 0m,
            carryoverExpiryDays = (int?)null, notes = (string?)null
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDates.StatusCode);
        var badCarryover = await admin.PostAsJsonAsync("/api/benefits/entitlements", new
        {
            enrollmentId = enrollment.Id, code = "BAD-CARRY", name = "Bad carryover",
            unit = (int)BenefitEntitlementUnit.Currency, periodType = (int)BenefitEntitlementPeriodType.Monthly,
            periodAmount = 300m, effectiveFrom = "2030-01-01", effectiveTo = "2030-03-31",
            prorateByDays = true, allowsCarryover = true, maxCarryoverAmount = 0m,
            carryoverExpiryDays = 20, notes = (string?)null
        });
        Assert.Equal(HttpStatusCode.BadRequest, badCarryover.StatusCode);

        var createResponse = await admin.PostAsJsonAsync("/api/benefits/entitlements", input);
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var entitlement = (await createResponse.Content.ReadFromJsonAsync<BenefitEntitlementView>())!;
        Assert.Equal("WELLNESS-2030", entitlement.Code);
        Assert.Equal("Wellness Allowance", entitlement.Name);
        Assert.Equal(enrollment.Id, entitlement.EnrollmentId);
        Assert.Equal("System Administrator", entitlement.EmployeeName);
        Assert.Equal("ENTITLE-ALLOWANCE", entitlement.PlanCode);
        Assert.Equal(154.84m, Assert.Single(entitlement.Periods).GrantedAmount);
        Assert.True(entitlement.Periods[0].PeriodStartDate == new DateOnly(2030, 1, 1));
        Assert.Equal(new DateOnly(2030, 1, 31), entitlement.Periods[0].PeriodEndDate);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/benefits/entitlements",
            input)).StatusCode);
        var foreignEnrollment = await admin.PostAsJsonAsync("/api/benefits/entitlements", new
        {
            enrollmentId = Guid.NewGuid(), code = "FOREIGN-ENR", name = "Foreign",
            unit = 1, periodType = 1, periodAmount = 10m, effectiveFrom = "2030-01-01",
            effectiveTo = "2030-01-31", prorateByDays = false, allowsCarryover = false,
            maxCarryoverAmount = 0m, carryoverExpiryDays = (int?)null, notes = (string?)null
        });
        Assert.Equal(HttpStatusCode.NotFound, foreignEnrollment.StatusCode);

        // Update with optimistic concurrency.
        var staleUpdate = await admin.PutAsJsonAsync($"/api/benefits/entitlements/{entitlement.Id}", new
        {
            name = "Stale", notes = entitlement.Notes, isActive = true,
            rowVersion = Convert.ToBase64String([9, 9, 9])
        });
        Assert.Equal(HttpStatusCode.Conflict, staleUpdate.StatusCode);
        var updateResponse = await admin.PutAsJsonAsync($"/api/benefits/entitlements/{entitlement.Id}", new
        {
            name = "Wellness Allowance 2030", notes = "Updated notes", isActive = true,
            rowVersion = entitlement.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        entitlement = (await updateResponse.Content.ReadFromJsonAsync<BenefitEntitlementView>())!;
        Assert.Equal("Wellness Allowance 2030", entitlement.Name);
        Assert.Equal("Updated notes", entitlement.Notes);

        // Materialize February: January closes, prorated balance carries over with an expiry date.
        var ensureFeb = await admin.PostAsJsonAsync($"/api/benefits/entitlements/{entitlement.Id}/periods/ensure",
            new { asOfDate = "2030-02-10" });
        Assert.Equal(HttpStatusCode.OK, ensureFeb.StatusCode);
        entitlement = (await ensureFeb.Content.ReadFromJsonAsync<BenefitEntitlementView>())!;
        Assert.Equal(2, entitlement.Periods.Length);
        Assert.Equal(BenefitEntitlementPeriodStatus.Closed, entitlement.Periods[0].Status);
        Assert.Equal(BenefitEntitlementPeriodStatus.Open, entitlement.Periods[1].Status);
        var february = entitlement.Periods[1];
        Assert.Equal(new DateOnly(2030, 2, 1), february.PeriodStartDate);
        Assert.Equal(new DateOnly(2030, 2, 28), february.PeriodEndDate);
        Assert.Equal(300m, february.GrantedAmount);
        Assert.Equal(154.84m, february.CarryoverAmount);
        Assert.Equal(new DateOnly(2030, 2, 21), february.CarryoverExpiresOn);
        Assert.Equal(454.84m, february.AvailableAmount);
        Assert.Equal(454.84m, entitlement.TotalAvailable);

        // Adjustments require a reason and cannot drive available balance below zero.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = 100m, reason = "", idempotencyKey = "adj-bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = -5000m, reason = "Too much", idempotencyKey = "adj-too-much" })).StatusCode);
        var adjustResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = 100m, reason = "Top-up", idempotencyKey = "adj-1" });
        Assert.Equal(HttpStatusCode.OK, adjustResponse.StatusCode);
        var adjustment = (await adjustResponse.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;
        Assert.Equal(BenefitLedgerEntryType.Adjustment, adjustment.EntryType);
        Assert.Equal(100m, adjustment.Amount);
        var adjustReplay = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = 100m, reason = "Top-up", idempotencyKey = "adj-1" });
        Assert.Equal(HttpStatusCode.OK, adjustReplay.StatusCode);
        Assert.Equal(adjustment.Id, (await adjustReplay.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!.Id);

        // Reserve, idempotent utilization, release, and reversal.
        var reserveResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations",
            new { amount = 120m, sourceReference = "CLAIM-1", reason = "Pending claim", idempotencyKey = "res-1" });
        Assert.Equal(HttpStatusCode.OK, reserveResponse.StatusCode);
        var reservation = (await reserveResponse.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;
        Assert.Equal(120m, reservation.Amount);
        Assert.Equal(120m, reservation.RemainingAmount);
        var reserveReplay = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations",
            new { amount = 120m, sourceReference = "CLAIM-1", reason = "Pending claim", idempotencyKey = "res-1" });
        Assert.Equal(HttpStatusCode.OK, reserveReplay.StatusCode);
        Assert.Equal(reservation.Id, (await reserveReplay.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations",
            new { amount = 10000m, idempotencyKey = "res-too-much" })).StatusCode);

        var utilizeResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{reservation.Id}/utilize",
            new { amount = 70m, sourceReference = "CLAIM-1", idempotencyKey = "util-1" });
        Assert.Equal(HttpStatusCode.OK, utilizeResponse.StatusCode);
        var utilization = (await utilizeResponse.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;
        Assert.Equal(70m, utilization.Amount);
        Assert.Equal(70m, utilization.RemainingAmount);
        Assert.Equal(reservation.Id, utilization.RelatedEntryId);
        var utilizeReplay = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{reservation.Id}/utilize",
            new { amount = 70m, sourceReference = "CLAIM-1", idempotencyKey = "util-1" });
        Assert.Equal(HttpStatusCode.OK, utilizeReplay.StatusCode);
        Assert.Equal(utilization.Id, (await utilizeReplay.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{reservation.Id}/utilize",
            new { amount = 100m, idempotencyKey = "util-over" })).StatusCode);

        var releaseResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{reservation.Id}/release",
            new { amount = 50m, idempotencyKey = "rel-1" });
        Assert.Equal(HttpStatusCode.OK, releaseResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{reservation.Id}/release",
            new { amount = 1m, idempotencyKey = "rel-over" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/utilizations/{utilization.Id}/reverse",
            new { amount = 80m, reason = "Too much", idempotencyKey = "rev-over" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/utilizations/{utilization.Id}/reverse",
            new { amount = 20m, reason = "", idempotencyKey = "rev-bad" })).StatusCode);
        var reverseResponse = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/utilizations/{utilization.Id}/reverse",
            new { amount = 20m, reason = "Billing correction", idempotencyKey = "rev-1" });
        Assert.Equal(HttpStatusCode.OK, reverseResponse.StatusCode);
        var reversal = (await reverseResponse.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;
        Assert.Equal(BenefitLedgerEntryType.Reversal, reversal.EntryType);
        Assert.Equal(20m, reversal.Amount);
        Assert.Equal(utilization.Id, reversal.RelatedEntryId);

        // Second reservation left open; utilization remains allowed against closed-period reservations.
        var secondReserve = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations",
            new { amount = 30m, idempotencyKey = "res-2" });
        Assert.Equal(HttpStatusCode.OK, secondReserve.StatusCode);
        var secondReservation = (await secondReserve.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;

        var ledgerBefore = (await admin.GetFromJsonAsync<BenefitLedgerEntryView[]>(
            $"/api/benefits/entitlements/{entitlement.Id}/ledger"))!;
        var februaryId = february.Id;
        Assert.Contains(ledgerBefore, x => x.Id == reservation.Id && x.EntryType == BenefitLedgerEntryType.Reservation);
        Assert.Contains(ledgerBefore, x => x.Id == utilization.Id && x.EntryType == BenefitLedgerEntryType.Utilization);
        Assert.Contains(ledgerBefore, x => x.RelatedEntryId == utilization.Id &&
            x.EntryType == BenefitLedgerEntryType.Reversal && x.Amount == 20m);

        var currentAfterOps = (await admin.GetFromJsonAsync<BenefitEntitlementView>(
            $"/api/benefits/entitlements/{entitlement.Id}"))!;
        Assert.Equal(504.84m - 30m, currentAfterOps.TotalAvailable);
        Assert.Equal(30m, currentAfterOps.TotalReserved);
        Assert.Equal(50m, currentAfterOps.TotalUtilized);

        // Advance to March: February closes, carryover expires, and new carryforward is capped.
        var ensureMar = await admin.PostAsJsonAsync($"/api/benefits/entitlements/{entitlement.Id}/periods/ensure",
            new { asOfDate = "2030-03-31" });
        Assert.Equal(HttpStatusCode.OK, ensureMar.StatusCode);
        entitlement = (await ensureMar.Content.ReadFromJsonAsync<BenefitEntitlementView>())!;
        Assert.Equal(3, entitlement.Periods.Length);
        var closedFebruary = entitlement.Periods.Single(x => x.Id == februaryId);
        Assert.Equal(BenefitEntitlementPeriodStatus.Closed, closedFebruary.Status);
        Assert.Equal(154.84m, closedFebruary.ExpiredAmount);
        var march = entitlement.Periods[2];
        Assert.Equal(BenefitEntitlementPeriodStatus.Open, march.Status);
        Assert.Equal(new DateOnly(2030, 3, 1), march.PeriodStartDate);
        Assert.Equal(200m, march.CarryoverAmount);
        Assert.Equal(new DateOnly(2030, 3, 21), march.CarryoverExpiresOn);
        Assert.Equal(200m, march.ExpiredAmount);
        Assert.Equal(300m, march.AvailableAmount);

        // Closed-period adjustments are rejected; closed-period utilization is still permitted.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = 10m, reason = "Closed period", idempotencyKey = "adj-closed",
                effectiveDate = "2030-02-15" })).StatusCode);
        var closedUtilize = await admin.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/reservations/{secondReservation.Id}/utilize",
            new { amount = 10m, idempotencyKey = "util-closed" });
        Assert.Equal(HttpStatusCode.OK, closedUtilize.StatusCode);
        var closedEntry = (await closedUtilize.Content.ReadFromJsonAsync<BenefitLedgerEntryView>())!;
        Assert.Equal(februaryId, closedEntry.PeriodId);
        Assert.Equal(new DateOnly(2030, 2, 1), closedEntry.PeriodStartDate);
        Assert.Equal(10m, closedEntry.RemainingAmount);

        // Foreign-company entitlement rows never appear in scoped queries or by id.
        var foreignCompany = Guid.NewGuid();
        Guid foreignId;
        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BenefitsDbContext>();
            var foreign = new BenefitEntitlement(foreignCompany, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                "FOREIGN-ENT", "Foreign entitlement", BenefitEntitlementUnit.Currency,
                BenefitEntitlementPeriodType.Monthly, 100m, new DateOnly(2030, 1, 1),
                new DateOnly(2030, 1, 31), false, false, 0m, null, null);
            db.Entitlements.Add(foreign);
            await db.SaveChangesAsync();
            foreignId = foreign.Id;
        }
        var listed = (await admin.GetFromJsonAsync<BenefitEntitlementView[]>("/api/benefits/entitlements"))!;
        Assert.Single(listed);
        Assert.Equal(entitlement.Id, listed[0].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(
            $"/api/benefits/entitlements/{foreignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(
            $"/api/benefits/entitlements/{Guid.NewGuid()}")).StatusCode);

        // RBAC: readers can inspect but cannot mutate; anonymous is rejected.
        using var reader = await CreateScopedUserAsync(admin, "benefits.entitlement-reader",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Organization, BenefitsPermissions.EntitlementsRead);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/benefits/entitlements")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/ledger")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/adjustments",
            new { amount = 10m, reason = "No manage", idempotencyKey = "adj-forbidden" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(
            $"/api/benefits/entitlements/{entitlement.Id}/ledger")).StatusCode);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var ensure = await admin.PostAsJsonAsync($"/api/benefits/entitlements/{entitlement.Id}/periods/ensure",
                new { asOfDate = "2030-04-01" });
            Assert.Equal(HttpStatusCode.OK, ensure.StatusCode);
            var closed = (await ensure.Content.ReadFromJsonAsync<BenefitEntitlementView>())!;
            Assert.Equal(BenefitEntitlementPeriodStatus.Closed, closed.Periods[^1].Status);
            Assert.Equal(0m, closed.TotalAvailable);
            Assert.Equal(500m, closed.Periods[^1].ExpiredAmount);
        }
    }
}

