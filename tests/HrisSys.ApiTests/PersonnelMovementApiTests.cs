using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;
using PersonnelManagement.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class PersonnelMovementApiTests : WebApplicationFactory<Program>
{
    private const string Movements = "/api/personnel/movements";
    private static readonly DateOnly Effective = new(2027, 2, 1);
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString());
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IFileStorage>();
            services.AddSingleton<IFileStorage, MemoryFiles>();
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<PersonnelManagementDbContext>>();
            services.AddDbContext<PersonnelManagementDbContext>(o => o.UseInMemoryDatabase(database + "-personnel"));
        });
    }

    [Fact]
    public async Task MovementDraftsValidateRulesCrossCompanyAuthorizationConflictsAndAttachments()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;

        var options = (await client.GetFromJsonAsync<EmployeeMovementOptions>(Movements + "/options"))!;
        Assert.NotEmpty(options.Employees);
        Assert.Equal(9, options.MovementTypes.Length);

        var promotion = options.MovementTypes.Single(t => t.Code == "PROMOTION").Id;
        var deptTransfer = options.MovementTypes.Single(t => t.Code == "DEPARTMENT-TRANSFER").Id;
        var companyTransfer = options.MovementTypes.Single(t => t.Code == "COMPANY-TRANSFER").Id;
        var regularization = options.MovementTypes.Single(t => t.Code == "REGULARIZATION").Id;
        var concurrent = options.MovementTypes.Single(t => t.Code == "CONCURRENT-ASSIGNMENT").Id;

        var emp = options.Employees.Single(e => e.Id == seed.ActiveEmployeeId);

        // Invalid movement-specific rules -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-BAD-1", emp.Id, deptTransfer, null, Effective, null, null, null,
                TargetDepartmentId: emp.DepartmentId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-BAD-2", emp.Id, promotion, null, Effective, null, null, null,
                TargetPositionId: emp.PositionId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-BAD-3", emp.Id, companyTransfer, null, Effective, null, null, null,
                TargetDepartmentId: seed.SecondDepartmentId, TargetPositionId: seed.SecondPositionId))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-BAD-4", emp.Id, regularization, null, Effective, null, null, null))).StatusCode);

        // Valid promotion draft
        var created = await ReadAsync<EmployeeMovementResponse>(await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput(" mv-2027-001 ", emp.Id, promotion, null, Effective, null, "  Merit promotion  ", "  Notes  ",
                TargetPositionId: seed.SecondPositionId, TargetDepartmentId: seed.SecondDepartmentId)));
        Assert.Equal("mv-2027-001", created.MovementNumber);
        Assert.Equal("Draft", created.Status);
        Assert.False(created.IsCrossCompany);
        Assert.Equal(2, created.Changes.Length);
        Assert.Contains(created.Changes, c => c.AttributeCode == "Position" && c.NewValueId == seed.SecondPositionId);
        Assert.Contains(created.Changes, c => c.AttributeCode == "Department" && c.NewValueId == seed.SecondDepartmentId);

        // Draft must not modify Organization master data
        await using (var scope = Services.CreateAsyncScope())
        {
            var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            var storedEmp = await org.Employees.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == emp.Id);
            Assert.Equal(emp.DepartmentId, storedEmp.DepartmentId);
            Assert.Equal(emp.PositionId, storedEmp.PositionId);
        }

        // Duplicate movement number -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-2027-001", OrganizationSeeder.DefaultEmployeeId, promotion, null, Effective.AddDays(1), null, null, null,
                TargetPositionId: seed.SecondPositionId))).StatusCode);

        // Conflicting movement for same employee & effective date -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-CONFLICT", emp.Id, deptTransfer, null, Effective, null, null, null,
                TargetDepartmentId: seed.SecondDepartmentId))).StatusCode);

        // Concurrent assignment on same date -> allowed
        var conc = await ReadAsync<EmployeeMovementResponse>(await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-CONC-1", emp.Id, concurrent, null, Effective, Effective.AddMonths(3), "Secondary", null,
                TargetDepartmentId: seed.SecondDepartmentId, TargetPositionId: seed.SecondPositionId)));
        Assert.Equal("Draft", conc.Status);

        // Filters
        var filtered = (await client.GetFromJsonAsync<EmployeeMovementResponse[]>(Movements +
            $"?employeeId={emp.Id}&movementTypeId={promotion}&status=Draft&effectiveFrom=2027-02-01&effectiveTo=2027-02-28"))!;
        Assert.Equal(created.Id, Assert.Single(filtered).Id);

        // Attachments
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nmemo")), "file", "memo.pdf");
        form.Add(new StringContent(Convert.ToBase64String(created.RowVersion)), "rowVersion");
        var att = await ReadAsync<MovementAttachmentResponse>(await client.PostAsync(Movements + "/" + created.Id + "/attachments", form));
        Assert.Equal("memo.pdf", att.FileName);
        var dl = await client.GetAsync(Movements + "/" + created.Id + "/attachments/" + att.Id + "/download");
        Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
        Assert.Equal("%PDF-1.7\nmemo", await dl.Content.ReadAsStringAsync());

        // Refresh & update draft
        created = (await client.GetFromJsonAsync<EmployeeMovementResponse>(Movements + "/" + created.Id))!;
        var updated = await ReadAsync<EmployeeMovementResponse>(await client.PutAsJsonAsync(Movements + "/" + created.Id,
            new EmployeeMovementInput("mv-2027-001", emp.Id, promotion, null, Effective.AddDays(1), null, "Updated", null,
                TargetPositionId: seed.SecondPositionId, RowVersion: created.RowVersion)));
        Assert.Equal(Effective.AddDays(1), updated.EffectiveDate);

        // Stale rowVersion -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Movements + "/" + created.Id,
            new EmployeeMovementInput("mv-2027-001", emp.Id, promotion, null, Effective.AddDays(2), null, null, null,
                TargetPositionId: seed.SecondPositionId, RowVersion: created.RowVersion))).StatusCode);

        // Cross-company transfer: succeeds when admin has access to OtherCompany
        var targetOpts = (await client.GetFromJsonAsync<EmployeeMovementOptions>(Movements + "/options?targetCompanyId=" + seed.OtherCompany))!;
        Assert.Equal(seed.OtherCompany, targetOpts.TargetCompanyId);
        var xfer = await ReadAsync<EmployeeMovementResponse>(await client.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-XFER-1", emp.Id, companyTransfer, seed.OtherCompany, Effective.AddDays(10), null, "Transfer", null,
                TargetDepartmentId: targetOpts.Departments[0].Id,
                TargetPositionId: targetOpts.Positions[0].Id,
                TargetEmploymentTypeId: targetOpts.EmploymentTypes[0].Id,
                TargetEmploymentStatusId: targetOpts.EmploymentStatuses[0].Id)));
        Assert.True(xfer.IsCrossCompany);
        Assert.Equal(seed.OtherCompany, xfer.TargetCompanyId);

        // Cancel movement
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(Movements + "/" + updated.Id + "/cancel",
            new MovementVersionInput(updated.RowVersion))).StatusCode);
        Assert.Equal("Cancelled", (await client.GetFromJsonAsync<EmployeeMovementResponse>(Movements + "/" + updated.Id))!.Status);

        // Unauthorized cross-company transfer -> 403 when target company grant is removed
        await RemoveTargetCompanyAccessAsync(seed.OtherCompany);
        using var restricted = await LoginAsync();
        Select(restricted, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await restricted.GetAsync(Movements + "/options?targetCompanyId=" + seed.OtherCompany)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await restricted.PostAsJsonAsync(Movements,
            new EmployeeMovementInput("MV-XFER-2", emp.Id, companyTransfer, seed.OtherCompany, Effective.AddDays(20), null, "Unauthorized", null,
                TargetDepartmentId: targetOpts.Departments[0].Id,
                TargetPositionId: targetOpts.Positions[0].Id,
                TargetEmploymentTypeId: targetOpts.EmploymentTypes[0].Id,
                TargetEmploymentStatusId: targetOpts.EmploymentStatuses[0].Id))).StatusCode);
    }

    [Fact]
    public void MovementMigrationHasNoPendingModelChanges()
    {
        using var db = new PersonnelManagementDbContext(new DbContextOptionsBuilder<PersonnelManagementDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private async Task<Seed> StartAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(org);

        var secondDept = new Department { CompanyId = Company.DefaultId, Code = "FIN", Name = "Finance" };
        var secondPos = new Position { CompanyId = Company.DefaultId, Code = "LEAD", Title = "Team Lead" };
        secondDept.Validate();
        secondPos.Validate();

        var active = new Employee
        {
            CompanyId = Company.DefaultId,
            EmployeeNumber = "EMP-MV-1",
            FirstName = "Active",
            LastName = "Employee",
            DepartmentId = OrganizationSeeder.AdminDepartmentId,
            PositionId = OrganizationSeeder.ManagerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId,
            EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        active.Validate();

        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        other.Validate();
        var otherDept = new Department { CompanyId = other.Id, Code = "OPSB", Name = "Operations B" };
        var otherPos = new Position { CompanyId = other.Id, Code = "POSB", Title = "Staff B" };
        var otherType = new EmploymentType { CompanyId = other.Id, Code = "PERMB", Name = "Permanent B" };
        var otherStatus = new EmploymentStatus { CompanyId = other.Id, Code = "ACTB", Name = "Active B", AllowsAccess = true };
        otherDept.Validate(); otherPos.Validate(); otherType.Validate(); otherStatus.Validate();

        using (org.BeginSetupScope())
        {
            org.AddRange(secondDept, secondPos, active, other, otherDept, otherPos, otherType, otherStatus);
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

        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return new Seed(client, other.Id, active.Id, secondDept.Id, secondPos.Id);
    }

    private async Task RemoveTargetCompanyAccessAsync(Guid otherCompanyId)
    {
        await using var scope = Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var assignments = await identity.UserRoles.Where(x => x.CompanyId == otherCompanyId).ToListAsync();
        identity.UserRoles.RemoveRange(assignments);
        var memberships = await identity.CompanyMemberships.Where(x => x.CompanyId == otherCompanyId).ToListAsync();
        identity.CompanyMemberships.RemoveRange(memberships);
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

    private sealed class MemoryFiles : IFileStorage
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> files = new();
        public async Task SaveAsync(string key, Stream content, CancellationToken ct)
        { using var buffer = new MemoryStream(); await content.CopyToAsync(buffer, ct); files[key] = buffer.ToArray(); }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) =>
            Task.FromResult<Stream?>(files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes, false) : null);
        public Task DeleteAsync(string key, CancellationToken ct) { files.TryRemove(key, out _); return Task.CompletedTask; }
    }

    private sealed record Seed(HttpClient Admin, Guid OtherCompany, Guid ActiveEmployeeId, Guid SecondDepartmentId, Guid SecondPositionId);
}
