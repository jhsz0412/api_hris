using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
using PersonnelManagement.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class PersonnelReferenceApiTests : WebApplicationFactory<Program>
{
    private const string ContractTypes = "/api/personnel/contract-types";
    private const string MovementTypes = "/api/personnel/movement-types";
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
        });
    }

    [Fact]
    public async Task ContractAndMovementTypesAreSeededValidatedAuditedAndCompanyScoped()
    {
        var (admin, otherCompany) = await StartAsync();
        using var client = admin;

        var contractTypes = (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(ContractTypes))!;
        Assert.Equal(6, contractTypes.Length);
        Assert.Equal(new[]
        {
            "CASUAL", "FIXED-TERM", "PERMANENT", "PROBATIONARY", "PROJECT-BASED", "SEASONAL"
        }, contractTypes.Select(x => x.Code).Order().ToArray());
        Assert.All(contractTypes, item => Assert.True(item.IsActive));

        var movementTypes = (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(MovementTypes))!;
        Assert.Equal(9, movementTypes.Length);
        Assert.Equal(new[]
        {
            "COMPANY-TRANSFER", "CONCURRENT-ASSIGNMENT", "DEMOTION", "DEPARTMENT-TRANSFER", "POSITION-CHANGE",
            "PROMOTION", "REASSIGNMENT", "REGULARIZATION", "SECONDMENT"
        }, movementTypes.Select(x => x.Code).Order().ToArray());

        var permanent = contractTypes.Single(x => x.Code == "PERMANENT");
        var input = new PersonnelReferenceTypeInput("PERMANENT", " Permanent Employee ", " Updated description ",
            true, permanent.RowVersion);
        var updated = await ReadAsync<PersonnelReferenceTypeResponse>(
            await client.PutAsJsonAsync(ContractTypes + "/" + permanent.Id, input));
        Assert.Equal("Permanent Employee", updated.Name);
        Assert.Equal("Updated description", updated.Description);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("permanent", "Duplicate", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("bad code", "Invalid", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("-BAD", "Invalid", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("LONG", new string('N', 101), null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("LONG-DESC", "Long description", new string('D', 501), true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(ContractTypes,
            new { code = "MISSING-NAME" })).StatusCode);

        var created = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("INTERN", "Internship", "Temporary internship contract.", true, null)));
        Assert.Equal("INTERN", created.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(ContractTypes + "/" + permanent.Id,
            input with { RowVersion = [1] })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(ContractTypes + "/" + permanent.Id + "/status",
            new PersonnelReferenceTypeStatusInput(false, [1]))).StatusCode);
        var disabled = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PutAsJsonAsync(
            ContractTypes + "/" + permanent.Id + "/status", new PersonnelReferenceTypeStatusInput(false, updated.RowVersion)));
        Assert.False(disabled.IsActive);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("INTERN", "Duplicate", null, true, null))).StatusCode);

        var acting = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PostAsJsonAsync(MovementTypes,
            new PersonnelReferenceTypeInput("ACTING", "Acting Assignment", null, true, null)));
        Assert.Equal("ACTING", acting.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(MovementTypes,
            new PersonnelReferenceTypeInput("acting", "Duplicate", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(MovementTypes,
            new PersonnelReferenceTypeInput("BAD CODE", "Invalid", null, true, null))).StatusCode);
        var movementDisabled = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PutAsJsonAsync(
            MovementTypes + "/" + acting.Id + "/status", new PersonnelReferenceTypeStatusInput(false, acting.RowVersion)));
        Assert.False(movementDisabled.IsActive);

        Select(client, otherCompany);
        var otherContracts = (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(ContractTypes))!;
        var otherMovements = (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(MovementTypes))!;
        Assert.Equal(6, otherContracts.Length);
        Assert.Equal(9, otherMovements.Length);
        Assert.DoesNotContain(otherContracts, x => x.Code == "INTERN");
        Assert.DoesNotContain(otherMovements, x => x.Code == "ACTING");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ContractTypes + "/" + created.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(ContractTypes + "/" + created.Id,
            new PersonnelReferenceTypeInput("INTERN", "Hijacked", null, true, created.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(ContractTypes + "/" + created.Id + "/status",
            new PersonnelReferenceTypeStatusInput(false, created.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(MovementTypes + "/" + acting.Id)).StatusCode);

        var otherCreated = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("INTERN", "Company B Internship", null, true, null)));
        Assert.NotEqual(created.Id, otherCreated.Id);

        Select(client, Company.DefaultId);
        Assert.Equal(7, (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(ContractTypes))!.Length);
        Assert.Equal(10, (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(MovementTypes))!.Length);
        Assert.Equal("Permanent Employee",
            (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse>(ContractTypes + "/" + permanent.Id))!.Name);

        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
            await new PersonnelReferenceSeeder(db).SeedAsync([Company.DefaultId, otherCompany]);
            await new PersonnelReferenceSeeder(db).SeedAsync([Company.DefaultId, otherCompany]);
            Assert.Equal(7, await db.ContractTypes.CountAsync(x => x.CompanyId == Company.DefaultId));
            Assert.Equal(10, await db.EmployeeMovementTypes.CountAsync(x => x.CompanyId == Company.DefaultId));
            Assert.Equal(7, await db.ContractTypes.CountAsync(x => x.CompanyId == otherCompany));
            Assert.Equal(9, await db.EmployeeMovementTypes.CountAsync(x => x.CompanyId == otherCompany));
            Assert.Equal("Permanent Employee",
                (await db.ContractTypes.SingleAsync(x => x.CompanyId == Company.DefaultId && x.Code == "PERMANENT")).Name);
            Assert.True(await db.AuditLogs.AnyAsync(log => log.Entity == "ContractType" && log.Action == "Added"));
            Assert.True(await db.AuditLogs.AnyAsync(log => log.Entity == "EmployeeMovementType" && log.Action == "Modified"));
        }
    }

    [Fact]
    public async Task ReferenceEndpointsRequireScopedPermissionsAndSingleCompany()
    {
        var (admin, otherCompany) = await StartAsync();
        using var adminClient = admin;

        using var anonymous = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ContractTypes)).StatusCode);

        adminClient.DefaultRequestHeaders.Remove("X-Company-Id");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(ContractTypes)).StatusCode);
        adminClient.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{otherCompany}");
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.GetAsync(ContractTypes)).StatusCode);
        adminClient.DefaultRequestHeaders.Remove("X-Company-Ids");
        Select(adminClient, Company.DefaultId);

        var existing = (await adminClient.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(ContractTypes))!.First();

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.ContractTypesRead);
        using var contractReader = await LoginAsync();
        Select(contractReader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await contractReader.GetAsync(ContractTypes)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await contractReader.GetAsync(ContractTypes + "/" + existing.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contractReader.GetAsync(MovementTypes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contractReader.PostAsJsonAsync(ContractTypes,
            new PersonnelReferenceTypeInput("NEW", "New", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contractReader.PutAsJsonAsync(ContractTypes + "/" + existing.Id,
            new PersonnelReferenceTypeInput(existing.Code, "Changed", null, true, existing.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await contractReader.PutAsJsonAsync(ContractTypes + "/" + existing.Id + "/status",
            new PersonnelReferenceTypeStatusInput(false, existing.RowVersion))).StatusCode);

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.ContractTypesRead,
            PersonnelManagementPermissions.MovementTypesRead);
        using var bothReader = await LoginAsync();
        Select(bothReader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await bothReader.GetAsync(ContractTypes)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bothReader.GetAsync(MovementTypes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bothReader.PostAsJsonAsync(MovementTypes,
            new PersonnelReferenceTypeInput("NEW", "New", null, true, null))).StatusCode);

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.MovementTypesManage);
        using var movementManager = await LoginAsync();
        Select(movementManager, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await movementManager.PostAsJsonAsync(MovementTypes,
            new PersonnelReferenceTypeInput("ACTING", "Acting", null, true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await movementManager.GetAsync(MovementTypes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await movementManager.GetAsync(ContractTypes)).StatusCode);
    }

    private async Task<(HttpClient Admin, Guid OtherCompany)> StartAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(organization);
        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        other.Validate();
        using (organization.BeginSetupScope())
        {
            organization.Companies.Add(other);
            await organization.SaveChangesAsync();
        }

        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seeder = new IdentitySeeder(identity, new PasswordService());
        await seeder.SeedAsync(password);
        await seeder.SeedGrantsAsync();
        Assert.Equal(10, await identity.Permissions.CountAsync(x => x.Code.StartsWith("personnel.")));

        var personnelDb = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
        await personnelDb.Database.EnsureCreatedAsync();
        await new PersonnelReferenceSeeder(personnelDb).SeedAsync([Company.DefaultId, other.Id]);

        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return (client, other.Id);
    }

    private async Task ReplaceAdministratorPermissionsAsync(params string[] codes)
    {
        await using var scope = Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await identity.Roles.Include(x => x.Permissions)
            .SingleAsync(x => x.Id == AdministrationService.AdministratorRoleId);
        var permissions = await identity.Permissions.Where(x => codes.Contains(x.Code)).ToArrayAsync();
        role.ReplacePermissions(permissions);
        await identity.SaveChangesAsync();
        await using var verify = Services.CreateAsyncScope();
        var check = await verify.ServiceProvider.GetRequiredService<IdentityDbContext>().Roles
            .Include(x => x.Permissions).SingleAsync(x => x.Id == AdministrationService.AdministratorRoleId);
        Assert.Equal(codes.Order().ToArray(), check.Permissions.Select(x => x.Code).Order().ToArray());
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
}
