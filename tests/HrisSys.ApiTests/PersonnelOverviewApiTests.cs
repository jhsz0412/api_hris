using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure.Persistence;
using Identity.Application.DTOs;
using Identity.Application.Services;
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
using PersonnelManagement.Application;
using PersonnelManagement.Domain;
using PersonnelManagement.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class PersonnelOverviewApiTests : WebApplicationFactory<Program>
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
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<PersonnelManagementDbContext>>();
            services.AddDbContext<PersonnelManagementDbContext>(o => o.UseInMemoryDatabase(database + "-personnel"));
            services.RemoveAll<IDbContextOptionsConfiguration<ApprovalsDbContext>>();
            services.AddDbContext<ApprovalsDbContext>(o => o.UseInMemoryDatabase(database + "-approvals"));
        });
    }

    [Fact]
    public async Task OverviewAndChronologicalHistoryRespectFiltersCompanyIsolationAndGroupRead()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;

        var overview = (await client.GetFromJsonAsync<PersonnelOverviewResponse>("/api/personnel/overview?withinDays=30"))!;
        Assert.Equal(1, overview.ActiveContractsCount);
        Assert.Equal(1, overview.UpcomingExpirationsCount);
        Assert.Equal(1, overview.CompletedMovementsCount);
        Assert.Equal(1, overview.ScheduledMovementsCount);
        Assert.Equal(1, overview.FailedMovementsCount);
        Assert.False(overview.IsGroupSummary);
        Assert.Single(overview.CompanyIds);

        // History combines Organization, Contract, and Completed Movement
        var history = (await client.GetFromJsonAsync<EmploymentHistoryEntry[]>($"/api/personnel/history?employeeId={OrganizationSeeder.DefaultEmployeeId}"))!;
        Assert.Contains(history, h => h.Source == "Organization");
        Assert.Contains(history, h => h.Source == "Contract");
        Assert.Contains(history, h => h.Source == "Movement");

        // Source filter works
        var movementOnly = (await client.GetFromJsonAsync<EmploymentHistoryEntry[]>($"/api/personnel/history?employeeId={OrganizationSeeder.DefaultEmployeeId}&source=Movement"))!;
        Assert.All(movementOnly, h => Assert.Equal("Movement", h.Source));
        Assert.Single(movementOnly);

        // Group-level cross-company summary works when identity.group.read is present and multiple companies selected
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{seed.OtherCompany}");
        var groupOverview = (await client.GetFromJsonAsync<PersonnelOverviewResponse>("/api/personnel/overview?includeGroupCompanies=true&withinDays=30"))!;
        Assert.True(groupOverview.IsGroupSummary);
        Assert.Equal(2, groupOverview.CompanyIds.Length);
        Assert.Equal(2, groupOverview.ActiveContractsCount);

        // Without identity.group.read, includeGroupCompanies=true is forbidden
        await RemoveGroupReadAsync();
        using var restricted = await LoginAsync();
        restricted.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{seed.OtherCompany}");
        Assert.Equal(HttpStatusCode.Forbidden, (await restricted.GetAsync("/api/personnel/overview?includeGroupCompanies=true")).StatusCode);
    }

    private async Task<Seed> StartAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(org);

        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        other.Validate();
        var otherDept = new Department { CompanyId = other.Id, Code = "OPSB", Name = "Operations B" };
        var otherPos = new Position { CompanyId = other.Id, Code = "POSB", Title = "Staff B" };
        var otherType = new EmploymentType { CompanyId = other.Id, Code = "PERMB", Name = "Permanent B" };
        var otherStatus = new EmploymentStatus { CompanyId = other.Id, Code = "ACTB", Name = "Active B", AllowsAccess = true };
        otherDept.Validate(); otherPos.Validate(); otherType.Validate(); otherStatus.Validate();
        var otherEmp = new Employee
        {
            CompanyId = other.Id, EmployeeNumber = "B-001", FirstName = "Other", LastName = "Emp",
            DepartmentId = otherDept.Id, PositionId = otherPos.Id, EmploymentTypeId = otherType.Id,
            EmploymentStatusId = otherStatus.Id, OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        otherEmp.Validate();

        using (org.BeginSetupScope())
        {
            org.AddRange(other, otherDept, otherPos, otherType, otherStatus, otherEmp);
            await org.SaveChangesAsync();
        }

        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seeder = new IdentitySeeder(identity, new PasswordService());
        await seeder.SeedAsync(password);
        await seeder.LinkAdministratorEmployeeAsync(OrganizationSeeder.DefaultEmployeeId);
        await seeder.SeedGrantsAsync();

        var adminRole = await identity.Roles.Include(r => r.Permissions).SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        var otherRole = new Role { CompanyId = other.Id, Name = "Company B Admin" };
        otherRole.ReplacePermissions(adminRole.Permissions);
        var otherAssignment = new UserRole { CompanyId = other.Id, UserId = AdministrationService.AdministratorId, RoleId = otherRole.Id, Role = otherRole };
        otherAssignment.Scopes.Add(new UserRoleScope { UserRoleId = otherAssignment.Id, ScopeType = ScopeType.Organization });
        identity.Roles.Add(otherRole);
        identity.UserRoles.Add(otherAssignment);
        identity.CompanyMemberships.Add(new CompanyMembership { CompanyId = other.Id, PrincipalId = AdministrationService.AdministratorId });
        await identity.SaveChangesAsync();

        var personnelDb = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
        await personnelDb.Database.EnsureCreatedAsync();
        personnelDb.Set<PersonnelCompanyReference>().AddRange(
            new PersonnelCompanyReference { Id = Company.DefaultId, TimeZone = "Asia/Manila" },
            new PersonnelCompanyReference { Id = other.Id, TimeZone = "Asia/Manila" });
        await personnelDb.SaveChangesAsync();
        await new PersonnelReferenceSeeder(personnelDb).SeedAsync([Company.DefaultId, other.Id]);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var ctA = await personnelDb.ContractTypes.FirstAsync(x => x.CompanyId == Company.DefaultId);
        var ctB = await personnelDb.ContractTypes.FirstAsync(x => x.CompanyId == other.Id);
        var mtA = await personnelDb.EmployeeMovementTypes.FirstAsync(x => x.CompanyId == Company.DefaultId);

        var c1 = new EmploymentContract { CompanyId = Company.DefaultId, Kind = EmploymentContractKind.New, IsPrimary = true };
        c1.ApplyDraft("OV-C1", OrganizationSeeder.DefaultEmployeeId, ctA.Id, today.AddDays(-10), today.AddDays(10), null, null, null);
        c1.Submit(Guid.NewGuid(), AdministrationService.AdministratorId);
        c1.ApplyApproval(EmploymentContractStatus.Approved);
        c1.ConfirmSignature(today.AddDays(-10), AdministrationService.AdministratorId, Guid.NewGuid());
        c1.Activate(today.AddDays(-10));

        var c2 = new EmploymentContract { CompanyId = other.Id, Kind = EmploymentContractKind.New, IsPrimary = true };
        c2.ApplyDraft("OV-C2", otherEmp.Id, ctB.Id, today.AddDays(-5), today.AddDays(60), null, null, null);
        c2.Submit(Guid.NewGuid(), AdministrationService.AdministratorId);
        c2.ApplyApproval(EmploymentContractStatus.Approved);
        c2.ConfirmSignature(today.AddDays(-5), AdministrationService.AdministratorId, Guid.NewGuid());
        c2.Activate(today.AddDays(-5));

        var mCompleted = new EmployeeMovement { CompanyId = Company.DefaultId };
        mCompleted.ApplyDraft("OV-M1", OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid(), mtA.Id, Company.DefaultId, today.AddDays(-1), null, "Done", null);
        mCompleted.Submit(Guid.NewGuid(), AdministrationService.AdministratorId);
        mCompleted.ApplyApproval(EmployeeMovementStatus.Approved, today);
        mCompleted.BeginExecution();
        mCompleted.CompleteExecution(today, null, false, null);

        var mScheduled = new EmployeeMovement { CompanyId = Company.DefaultId };
        mScheduled.ApplyDraft("OV-M2", OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid(), mtA.Id, Company.DefaultId, today.AddDays(5), null, "Future", null);
        mScheduled.Submit(Guid.NewGuid(), AdministrationService.AdministratorId);
        mScheduled.ApplyApproval(EmployeeMovementStatus.Approved, today);

        var mFailed = new EmployeeMovement { CompanyId = Company.DefaultId };
        mFailed.ApplyDraft("OV-M3", OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid(), mtA.Id, Company.DefaultId, today, null, "Failed", null);
        mFailed.Submit(Guid.NewGuid(), AdministrationService.AdministratorId);
        mFailed.ApplyApproval(EmployeeMovementStatus.Approved, today);
        mFailed.BeginExecution();
        mFailed.FailExecution("Stale snapshot");

        personnelDb.AddRange(c1, c2, mCompleted, mScheduled, mFailed);
        await personnelDb.SaveChangesAsync();

        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return new Seed(client, other.Id);
    }

    private async Task RemoveGroupReadAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var roles = await identity.Roles.Include(r => r.Permissions).ToListAsync();
        foreach (var role in roles)
            role.ReplacePermissions(role.Permissions.Where(p => p.Code != "identity.group.read").ToArray());
        await identity.SaveChangesAsync();
    }

    private async Task<HttpClient> LoginAsync()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        var session = await ReadAsync<LoginResponse>(await client.PostAsJsonAsync("/api/users/login",
            new { username = "administrator", password }));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static void Select(HttpClient client, Guid company)
    {
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Id", company.ToString());
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed record Seed(HttpClient Admin, Guid OtherCompany);
}
