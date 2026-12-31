using System.Net;
using System.Text;
using Organization.Application.Interfaces;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure.Persistence;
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
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;
using PersonnelManagement.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class EmploymentContractApiTests : WebApplicationFactory<Program>
{
    private const string Contracts = "/api/personnel/contracts";
    private const string ContractTypes = "/api/personnel/contract-types";
    private static readonly DateOnly Start = new(2027, 1, 1);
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
            services.RemoveAll<IDbContextOptionsConfiguration<ApprovalsDbContext>>();
            services.AddDbContext<ApprovalsDbContext>(o => o.UseInMemoryDatabase(database + "-approvals"));
        });
    }

    [Fact]
    public async Task ContractDraftsAreValidatedVersionedAuditedAndScopedByCompany()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;
        var employee = OrganizationSeeder.DefaultEmployeeId;

        var options = await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options");
        Assert.NotNull(options);
        Assert.Equal(6, options.ContractTypes.Length);
        Assert.All(options.ContractTypes, type => Assert.True(!string.IsNullOrWhiteSpace(type.Code)));
        Assert.Equal(2, options.Employees.Length);
        Assert.Contains(options.Employees, item => item.Id == employee && item.EmployeeNumber == "ADMIN-001");
        Assert.Contains(options.Employees, item => item.Id == seed.ActiveEmployeeId && item.EmployeeNumber == "EMP-ACTIVE");
        Assert.DoesNotContain(options.Employees, item => item.Id == seed.ArchivedEmployeeId);

        var permanent = options.ContractTypes.Single(type => type.Code == "PERMANENT");
        var probationary = options.ContractTypes.Single(type => type.Code == "PROBATIONARY");

        Select(client, seed.OtherCompany);
        var otherOptions = (await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!;
        Assert.Single(otherOptions.Employees);
        Assert.Equal(seed.OtherEmployeeId, otherOptions.Employees[0].Id);
        Assert.Equal(6, otherOptions.ContractTypes.Length);
        var otherType = otherOptions.ContractTypes[0];
        Select(client, Company.DefaultId);

        var created = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input(" hc-2027-001 ", employee, permanent.Id, Start, Start.AddMonths(11),
                Start, Start.AddMonths(3), "  First contract notes  ")));
        Assert.Equal("hc-2027-001", created.ContractNumber);
        Assert.Equal(employee, created.EmployeeId);
        Assert.Equal("System Administrator", created.EmployeeName);
        Assert.Equal("ADMIN-001", created.EmployeeNumber);
        Assert.Equal(permanent.Id, created.ContractTypeId);
        Assert.Equal("Permanent", created.ContractTypeName);
        Assert.Equal("PERMANENT", created.ContractTypeCode);
        Assert.Equal(Start, created.StartDate);
        Assert.Equal(Start.AddMonths(11), created.EndDate);
        Assert.Equal(Start, created.ProbationStartDate);
        Assert.Equal(Start.AddMonths(3), created.ProbationEndDate);
        Assert.Equal("First contract notes", created.Notes);
        Assert.Equal("Draft", created.Status);
        Assert.NotEqual(default, created.CreatedAtUtc);
        Assert.Null(created.UpdatedAtUtc);
        Assert.NotNull(created.RowVersion);

        var listed = (await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts))!;
        var listedItem = Assert.Single(listed);
        Assert.Equal(created.Id, listedItem.Id);
        Assert.Equal("System Administrator", listedItem.EmployeeName);
        Assert.Equal("Permanent", listedItem.ContractTypeName);
        var fetched = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + created.Id))!;
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal("hc-2027-001", fetched.ContractNumber);
        Assert.Equal("First contract notes", fetched.Notes);
        Assert.Equal("Draft", fetched.Status);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Contracts,
            Input("HC-2027-001", employee, permanent.Id, Start, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Contracts,
            Input("  hc-2027-001  ", seed.ActiveEmployeeId, permanent.Id, Start, null, null, null, null))).StatusCode);

        var invalidInputs = new[]
        {
            Input("hc-2027-001", employee, permanent.Id, Start, Start.AddDays(-1), null, null, null),
            Input("HC-BAD-1", employee, permanent.Id, Start, null, Start, null, null),
            Input("HC-BAD-2", employee, permanent.Id, Start, null, Start.AddDays(-1), Start, null),
            Input("HC-BAD-3", employee, permanent.Id, Start, Start.AddMonths(1),
                Start.AddDays(5), Start.AddMonths(2), null),
            Input("   ", employee, permanent.Id, Start, null, null, null, null),
            Input(new string('N', 51), employee, permanent.Id, Start, null, null, null, null),
            Input("HC-BAD-4", employee, permanent.Id, Start, null, null, null, new string('T', 1001)),
            Input("HC-BAD-5", seed.ArchivedEmployeeId, permanent.Id, Start, null, null, null, null),
            Input("HC-BAD-6", seed.OtherEmployeeId, permanent.Id, Start, null, null, null, null),
            Input("HC-BAD-7", Guid.NewGuid(), permanent.Id, Start, null, null, null, null),
            Input("HC-BAD-8", employee, otherType.Id, Start, null, null, null, null),
            Input("HC-BAD-9", employee, Guid.NewGuid(), Start, null, null, null, null),
            Input("HC-BAD-10", employee, Guid.Empty, Start, null, null, null, null),
            Input("HC-BAD-11", Guid.Empty, permanent.Id, Start, null, null, null, null),
            Input("HC-BAD-12", employee, permanent.Id, default, null, null, null, null)
        };
        foreach (var invalid in invalidInputs)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts, invalid)).StatusCode);

        var updated = await ReadAsync<EmploymentContractResponse>(await client.PutAsJsonAsync(
            Contracts + "/" + created.Id,
            Input(" HC-2027-001-B ", employee, probationary.Id, Start, Start.AddMonths(6),
                null, null, "   ", created.RowVersion)));
        Assert.Equal("HC-2027-001-B", updated.ContractNumber);
        Assert.Equal(probationary.Id, updated.ContractTypeId);
        Assert.Null(updated.ProbationStartDate);
        Assert.Null(updated.ProbationEndDate);
        Assert.Null(updated.Notes);
        Assert.Equal("Draft", updated.Status);
        Assert.NotEqual(default, updated.UpdatedAtUtc);
        Assert.NotNull(updated.RowVersion);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Contracts + "/" + created.Id,
            Input("HC-2027-001-B", employee, permanent.Id, Start, null, null, null, null, [1]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(Contracts + "/" + created.Id,
            Input("HC-2027-001-B", employee, permanent.Id, Start, null, null, null, null, null))).StatusCode);

        var second = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("HC-2027-002", seed.ActiveEmployeeId, permanent.Id, Start, null, null, null, null)));
        Assert.Equal("Active Employee", second.EmployeeName);
        Assert.Equal("EMP-ACTIVE", second.EmployeeNumber);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Contracts + "/" + second.Id,
            Input("hc-2027-001-b", seed.ActiveEmployeeId, permanent.Id, Start, null, null, null, null,
                second.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(Contracts + "/" + second.Id,
            Input("HC-2027-002", seed.ArchivedEmployeeId, permanent.Id, Start, null, null, null, null,
                second.RowVersion))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.DeleteAsync(Contracts + "/" + second.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.DeleteAsync(Contracts + "/" + second.Id + "?rowVersion=***")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(
            Contracts + "/" + second.Id + "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String([1])))).StatusCode);
        var deleted = await client.DeleteAsync(
            Contracts + "/" + second.Id + "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(second.RowVersion)));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal("Cancelled", (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + second.Id))!.Status);

        var locked = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("HC-2027-003", employee, permanent.Id, Start, null, null, null, null)));
        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
            var stored = await db.EmploymentContracts.SingleAsync(item => item.Id == locked.Id);
            db.Entry(stored).Property(nameof(EmploymentContract.Status)).CurrentValue =
                EmploymentContractStatus.PendingApproval;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Contracts + "/" + locked.Id,
            Input("HC-2027-003", employee, permanent.Id, Start, null, null, null, null, locked.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(Contracts + "/" + locked.Id +
            "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(locked.RowVersion)))).StatusCode);
        Assert.Equal("PendingApproval",
            (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + locked.Id))!.Status);

        var typeList = (await client.GetFromJsonAsync<PersonnelReferenceTypeResponse[]>(ContractTypes))!;
        var disabled = await ReadAsync<PersonnelReferenceTypeResponse>(await client.PutAsJsonAsync(
            ContractTypes + "/" + probationary.Id + "/status",
            new PersonnelReferenceTypeStatusInput(false,
                typeList.Single(type => type.Id == probationary.Id).RowVersion)));
        Assert.False(disabled.IsActive);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts,
            Input("HC-INACTIVE", employee, probationary.Id, Start, null, null, null, null))).StatusCode);
        Assert.Equal(5, (await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!
            .ContractTypes.Length);
        Assert.Contains((await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts))!,
            item => item.ContractTypeId == probationary.Id && item.Status == "Draft");

        Select(client, seed.OtherCompany);
        Assert.Empty((await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Contracts + "/" + created.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(Contracts + "/" + created.Id,
            Input("HC-2027-001-B", seed.OtherEmployeeId, otherType.Id, Start, null, null, null, null,
                updated.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(Contracts + "/" + created.Id +
            "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(updated.RowVersion)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts,
            Input("HC-OTHER-001", employee, otherType.Id, Start, null, null, null, null))).StatusCode);
        var otherContract = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("hc-2027-001-b", seed.OtherEmployeeId, otherType.Id, Start, null, null, null, null)));
        Assert.Equal(seed.OtherEmployeeId, otherContract.EmployeeId);
        Assert.NotEqual(created.Id, otherContract.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Contracts,
            Input("HC-2027-001-B", seed.OtherEmployeeId, otherType.Id, Start, null, null, null, null))).StatusCode);

        Select(client, Company.DefaultId);
        var own = (await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts))!;
        Assert.Equal(3, own.Length);
        Assert.Contains(own, item => item.Id == created.Id);
        Assert.DoesNotContain(own, item => item.Id == otherContract.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Contracts + "/" + otherContract.Id)).StatusCode);

        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Entity == "EmploymentContract" && log.Action == "Added" && log.RecordKey == created.Id.ToString()));
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Entity == "EmploymentContract" && log.Action == "Modified" && log.RecordKey == created.Id.ToString()));
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Entity == "EmploymentContract" && log.Action == "Modified" && log.RecordKey == second.Id.ToString()));
            Assert.True(await db.AuditLogs.AnyAsync(log =>
                log.Entity == "EmploymentContract" && log.Action == "Modified" && log.RecordKey == locked.Id.ToString()));
            Assert.Equal(1, await db.EmploymentContracts.CountAsync(item => item.CompanyId == seed.OtherCompany));
        }
    }

    [Fact]
    public async Task ContractEndpointsRequireScopedPermissionsAndSingleCompany()
    {
        var seed = await StartAsync();
        using var adminClient = seed.Admin;

        using var anonymous = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Contracts)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Contracts + "/options")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Contracts,
            Input("HC-ANON", OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid(), Start, null, null, null, null))).StatusCode);

        adminClient.DefaultRequestHeaders.Remove("X-Company-Id");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(Contracts)).StatusCode);
        adminClient.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{seed.OtherCompany}");
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.GetAsync(Contracts)).StatusCode);
        adminClient.DefaultRequestHeaders.Remove("X-Company-Ids");
        Select(adminClient, Company.DefaultId);

        var options = (await adminClient.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!;
        var employee = OrganizationSeeder.DefaultEmployeeId;
        var type = options.ContractTypes.Single(item => item.Code == "PERMANENT").Id;
        var draft = await ReadAsync<EmploymentContractResponse>(await adminClient.PostAsJsonAsync(Contracts,
            Input("HC-PERM-001", employee, type, Start, null, null, null, null)));

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.ContractsRead);
        using var reader = await LoginAsync();
        Select(reader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Contracts)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Contracts + "/options")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Contracts + "/" + draft.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Contracts + "/" + draft.Id + "/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Contracts + "/" + draft.Id + "/attachments")).StatusCode);
        using (var emptyUpload = new MultipartFormDataContent())
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync(Contracts + "/" + draft.Id + "/attachments", emptyUpload)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync(Contracts + "/" + draft.Id + "/attachments/" + Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Contracts,
            Input("HC-READER", employee, type, Start, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(Contracts + "/" + draft.Id,
            Input("HC-PERM-001", employee, type, Start, null, null, null, null, draft.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync(Contracts + "/" + draft.Id +
            "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(draft.RowVersion)))).StatusCode);

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.ContractsManage);
        using var manager = await LoginAsync();
        Select(manager, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts + "/options")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts + "/" + draft.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts + "/" + draft.Id + "/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts + "/" + draft.Id + "/attachments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Contracts + "/" + draft.Id + "/attachments/" + Guid.NewGuid() + "/download")).StatusCode);
        var managed = await ReadAsync<EmploymentContractResponse>(await manager.PostAsJsonAsync(Contracts,
            Input("HC-MANAGED", employee, type, Start, null, null, null, null)));
        var managedUpdate = await ReadAsync<EmploymentContractResponse>(await manager.PutAsJsonAsync(
            Contracts + "/" + managed.Id,
            Input("HC-MANAGED-2", employee, type, Start, null, null, null, null, managed.RowVersion)));
        Assert.Equal("HC-MANAGED-2", managedUpdate.ContractNumber);
        var managedDelete = await manager.DeleteAsync(Contracts + "/" + managed.Id +
            "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(managedUpdate.RowVersion)));
        Assert.Equal(HttpStatusCode.NoContent, managedDelete.StatusCode);

        await ReplaceAdministratorPermissionsAsync(PersonnelManagementPermissions.ContractTypesRead,
            PersonnelManagementPermissions.MovementTypesRead);
        using var referenceReader = await LoginAsync();
        Select(referenceReader, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await referenceReader.GetAsync(Contracts)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await referenceReader.GetAsync(Contracts + "/options")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await referenceReader.PostAsJsonAsync(Contracts,
            Input("HC-OTHER-PERM", employee, type, Start, null, null, null, null))).StatusCode);
    }

    [Fact]
    public void ContractUpgradeIsAdditiveAndBackfillsHistoricalBaselineWithoutConnectingToDatabase()
    {
        using var db = new PersonnelManagementDbContext(new DbContextOptionsBuilder<PersonnelManagementDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var script = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().GenerateScript(
            "20261228075241_AddEmploymentContracts", "20261228084232_CompleteContractDrafts",
            Microsoft.EntityFrameworkCore.Migrations.MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("INSERT INTO [PersonnelManagement].[EmploymentContractVersions]", script);
        Assert.Contains("FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER", script);
        Assert.Contains("[Version] int NOT NULL DEFAULT 1", script);
        Assert.Contains("[IsPrimary] bit NOT NULL DEFAULT CAST(0 AS bit)", script);
        Assert.Contains("REFERENCES [Organization].[Departments] ([CompanyId], [Id])", script);
        Assert.Contains("REFERENCES [Organization].[Positions] ([CompanyId], [Id])", script);
        Assert.DoesNotContain("DROP TABLE", script);
        Assert.DoesNotContain("DELETE FROM", script);
    }

    [Fact]
    public async Task PrimaryPeriodsReferencesFiltersAndConcurrentWritesAreEnforced()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;
        var options = (await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!;
        var input = Input("PRIMARY", OrganizationSeeder.DefaultEmployeeId, options.ContractTypes[0].Id,
            Start, Start.AddMonths(6), null, null, null) with
        {
            IsPrimary = true, DepartmentId = options.Departments[0].Id,
            PositionId = options.Positions[0].Id, JobTitle = " Contractual role ", Terms = " Terms ", Remarks = " Remarks "
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts,
            input with { ContractNumber = "DRAFT-SIGNED", SignedDate = Start.AddDays(-1) })).StatusCode);
        var created = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts, input));
        Assert.Equal("Contractual role", created.JobTitle);
        Assert.Equal("Terms", created.Terms);
        Assert.Equal(1, created.Version);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Contracts, input with
            { ContractNumber = "OVERLAP", StartDate = created.EndDate!.Value })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts, input with
            { ContractNumber = "PREVIOUS-BYPASS", StartDate = Start.AddDays(1), PreviousContractId = created.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts, input with
            { ContractNumber = "BAD-DEPT", DepartmentId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts, input with
            { ContractNumber = "BAD-POS", PositionId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts, input with
            { ContractNumber = "BAD-PREV", PreviousContractId = Guid.NewGuid() })).StatusCode);
        var separate = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            input with { ContractNumber = "SEPARATE", EmployeeId = seed.ActiveEmployeeId }));
        var nextInput = input with { ContractNumber = "NEXT", StartDate = created.EndDate.Value.AddDays(1), EndDate = null };
        var concurrent = await Task.WhenAll(client.PostAsJsonAsync(Contracts, nextInput),
            client.PostAsJsonAsync(Contracts, nextInput with { ContractNumber = "NEXT-OTHER" }));
        Assert.Single(concurrent, x => x.IsSuccessStatusCode);
        Assert.Single(concurrent, x => x.StatusCode == HttpStatusCode.Conflict);
        var filtered = (await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts +
            $"?employeeId={created.EmployeeId}&status=Draft&expiresFrom=2027-01-01&expiresTo=2027-12-31"))!;
        Assert.Equal(created.Id, Assert.Single(filtered).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Contracts + "?status=unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Contracts + "?expiresFrom=2028-01-01&expiresTo=2027-01-01")).StatusCode);
        var updated = await ReadAsync<EmploymentContractResponse>(await client.PutAsJsonAsync(Contracts + "/" + created.Id,
            input with { Terms = "Changed terms", RowVersion = created.RowVersion }));
        Assert.Equal(2, updated.Version);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Contracts + "/" + created.Id,
            input with { RowVersion = created.RowVersion })).StatusCode);
        var history = (await client.GetFromJsonAsync<ContractVersionResponse[]>(Contracts + "/" + created.Id + "/versions"))!;
        Assert.Equal(2, history.Length);
        Assert.Contains("Changed terms", history[0].SnapshotJson);
        Assert.DoesNotContain("Changed terms", history[1].SnapshotJson);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(Contracts + "/" + created.Id + "/cancel",
            new ContractVersionInput(updated.RowVersion))).StatusCode);
        Assert.Equal("Cancelled", (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + created.Id))!.Status);
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
        var snapshot = await db.EmploymentContractVersions.FirstAsync(x => x.ContractId == created.Id);
        db.Entry(snapshot).Property(x => x.SnapshotJson).CurrentValue = "tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var cancelled = await db.EmploymentContracts.SingleAsync(x => x.Id == created.Id);
        cancelled.Terms = "tampered";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.EmploymentContracts.Remove(await db.EmploymentContracts.SingleAsync(x => x.Id == separate.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(true));
    }

    [Fact]
    public async Task AttachmentsArePrivateValidatedVersionedAndDraftOnly()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;
        var options = (await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!;
        var draft = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("ATTACH", OrganizationSeeder.DefaultEmployeeId, options.ContractTypes[0].Id, Start, null, null, null, null)));
        var path = Contracts + "/" + draft.Id;
        async Task<HttpResponseMessage> Upload(string name, string content, byte[] version)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.ASCII.GetBytes(content)), "file", name);
            form.Add(new StringContent(Convert.ToBase64String(version)), "rowVersion");
            return await client.PostAsync(path + "/attachments", form);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("bad.exe", "%PDF-content", draft.RowVersion)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("bad.png", "%PDF-content", draft.RowVersion)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("virus.pdf", "%PDF-1.7\n" +
            @"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*", draft.RowVersion)).StatusCode);
        var uploaded = await ReadAsync<ContractAttachmentResponse>(await Upload("../signed.pdf", "%PDF-1.7\ncontract", draft.RowVersion));
        Assert.Equal("signed.pdf", uploaded.FileName);
        var downloadPath = path + "/attachments/" + uploaded.Id + "/download";
        var download = await client.GetAsync(downloadPath);
        Assert.Equal("%PDF-1.7\ncontract", await download.Content.ReadAsStringAsync());
        Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Contains("no-store", download.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));
        Assert.DoesNotContain("storageKey", await client.GetStringAsync(path + "/attachments"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storageKey", await client.GetStringAsync(path + "/versions"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Conflict, (await Upload("stale.pdf", "%PDF-1.7\nstale", draft.RowVersion)).StatusCode);
        Select(client, seed.OtherCompany);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(downloadPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path + "/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path + "/attachments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Upload("other.pdf", "%PDF-1.7\nother", draft.RowVersion)).StatusCode);
        Select(client, Company.DefaultId);
        draft = (await client.GetFromJsonAsync<EmploymentContractResponse>(path))!;
        Assert.Equal(2, draft.Version);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path + "/attachments/" + uploaded.Id +
            "?rowVersion=" + Uri.EscapeDataString(Convert.ToBase64String(draft.RowVersion)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(downloadPath)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<ContractAttachmentResponse[]>(path + "/attachments"))!);
        draft = (await client.GetFromJsonAsync<EmploymentContractResponse>(path))!;
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(path + "/cancel", new ContractVersionInput(draft.RowVersion))).StatusCode);
        draft = (await client.GetFromJsonAsync<EmploymentContractResponse>(path))!;
        Assert.Equal(HttpStatusCode.Conflict, (await Upload("cancelled.pdf", "%PDF-1.7\ncancelled", draft.RowVersion)).StatusCode);
        Assert.Equal(4, (await client.GetFromJsonAsync<ContractVersionResponse[]>(path + "/versions"))!.Length);
    }

    [Fact]
    public async Task ContractLifecycleApprovalsSignatureActivationRenewalExpirationAndTerminationWork()
    {
        var seed = await StartAsync();
        using var client = seed.Admin;
        var options = (await client.GetFromJsonAsync<EmploymentContractOptions>(Contracts + "/options"))!;
        var permanent = options.ContractTypes.Single(t => t.Code == "PERMANENT").Id;
        var companyZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, companyZone));

        var wf = await ReadAsync<ApprovalWorkflowDetails>(await client.PostAsJsonAsync("/api/approvals/workflows",
            new ApprovalWorkflowInput("EMPLOYMENT_CONTRACT", "CONTRACT", "Contract approval", ApprovalMode.Sequential, 1,
                ApprovalCoverageMode.AllEmployees, today.AddDays(-1), null,
                [new ApprovalLevelInput(1, "HR Review", ApprovalCompletionRule.AllRequired, [OrganizationSeeder.DefaultEmployeeId], true)],
                [], null)));
        await ReadAsync<ApprovalWorkflowDetails>(await client.PutAsJsonAsync($"/api/approvals/workflows/{wf.Workflow.Id}/status",
            new ApprovalWorkflowStatusInput(true, wf.RowVersion)));

        async Task<EmploymentContractResponse> DecideAndDeliverAsync(Guid contractId, ApprovalDecision decision, string? comment = null)
        {
            var approval = (await client.GetFromJsonAsync<ApprovalConsumerStatus>(Contracts + "/" + contractId + "/approval"))!;
            var inbox = (await client.GetFromJsonAsync<ApprovalInboxPage>("/api/approvals/inbox?status=Pending"))!;
            var task = inbox.Items.Single(x => x.RequestId == approval.Request.RequestId);
            await ReadAsync<ApprovalDecisionResult>(await client.PostAsJsonAsync(
                $"/api/approvals/inbox/{Company.DefaultId}/{task.RequestId}/tasks/{task.Id}/decision",
                new { decision, comment }));
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
            var req = await db.Requests.SingleAsync(x => x.Id == approval.Request.RequestId);
            var outbox = await db.OutboxMessages.SingleAsync(x => x.RequestId == req.Id);
            var handler = scope.ServiceProvider.GetServices<IApprovalOutcomeHandler>()
                .Single(h => h.ApplicationTypeCode == "EMPLOYMENT_CONTRACT");
            var outcome = new ApprovalOutcomeV1(outbox.Id, req.CompanyId, "EMPLOYMENT_CONTRACT", req.SourceRecordId,
                req.ApplicantEmployeeId, req.Id, req.SubmissionKey,
                decision == ApprovalDecision.Approve ? ApprovalOutcome.Approved : ApprovalOutcome.Rejected, outbox.OccurredAtUtc);
            await handler.ApplyAsync(outcome, default);
            await handler.ApplyAsync(outcome, default); // idempotent duplicate delivery
            return (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + contractId))!;
        }

        // 1. Rejection path
        var rejectedDraft = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("LC-REJ", seed.ActiveEmployeeId, permanent, today, today.AddDays(30), null, null, null) with { IsPrimary = true }));
        var submittedRej = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + rejectedDraft.Id + "/submit", new ContractVersionInput(rejectedDraft.RowVersion)));
        Assert.Equal("PendingApproval", submittedRej.Status);
        var rejected = await DecideAndDeliverAsync(rejectedDraft.Id, ApprovalDecision.Reject, "Needs revision");
        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Contracts + "/" + rejected.Id,
            Input("LC-REJ", seed.ActiveEmployeeId, permanent, today, today.AddDays(30), null, null, null, rejected.RowVersion))).StatusCode);

        // 2. Approval -> Signed upload -> Confirm signature -> Future-dated stays Signed -> Effective activation
        var futureStart = today.AddDays(5);
        var draft = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("LC-001", seed.ActiveEmployeeId, permanent, futureStart, today.AddDays(25), null, null, null) with { IsPrimary = true }));
        var submitted = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + draft.Id + "/submit", new ContractVersionInput(draft.RowVersion)));
        Assert.Equal("PendingApproval", submitted.Status);
        var approved = await DecideAndDeliverAsync(draft.Id, ApprovalDecision.Approve);
        Assert.Equal("Approved", approved.Status);
        Assert.Null(approved.SignedDate);
        Assert.Equal("Active", approved.EmploymentStatusName);

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nsigned")), "file", "signed.pdf");
        form.Add(new StringContent(Convert.ToBase64String(approved.RowVersion)), "rowVersion");
        var signedDoc = await ReadAsync<ContractAttachmentResponse>(await client.PostAsync(Contracts + "/" + approved.Id + "/attachments", form));
        approved = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + approved.Id))!;

        var signed = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + approved.Id + "/confirm-signature",
            new ContractSignatureInput(today, signedDoc.Id, approved.RowVersion)));
        Assert.Equal("Signed", signed.Status);
        Assert.Equal(today, signed.SignedDate);
        Assert.Equal(signedDoc.Id, signed.SignedAttachmentId);

        await using (var scope = Services.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<EmploymentContractService>();
            await svc.ProcessEffectiveDatesAsync(Company.DefaultId, default);
        }
        Assert.Equal("Signed", (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + signed.Id))!.Status);

        // Create an immediate-effective contract to test activation, expiring query, renewal & supersession
        var activeDraft = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("LC-NOW", OrganizationSeeder.DefaultEmployeeId, permanent, today.AddDays(-2), today.AddDays(10), null, null, null) with { IsPrimary = true }));
        await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts + "/" + activeDraft.Id + "/submit", new ContractVersionInput(activeDraft.RowVersion)));
        var activeApproved = await DecideAndDeliverAsync(activeDraft.Id, ApprovalDecision.Approve);
        using var form2 = new MultipartFormDataContent();
        form2.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nsigned2")), "file", "signed2.pdf");
        form2.Add(new StringContent(Convert.ToBase64String(activeApproved.RowVersion)), "rowVersion");
        var doc2 = await ReadAsync<ContractAttachmentResponse>(await client.PostAsync(Contracts + "/" + activeApproved.Id + "/attachments", form2));
        activeApproved = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + activeApproved.Id))!;
        await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + activeApproved.Id + "/confirm-signature",
            new ContractSignatureInput(today, doc2.Id, activeApproved.RowVersion)));

        await using (var scope = Services.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<EmploymentContractService>();
            await svc.ProcessEffectiveDatesAsync(Company.DefaultId, default);
        }
        var active = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + activeDraft.Id))!;
        Assert.Equal("Active", active.Status);
        Assert.Equal(today, active.ActivatedDate);

        var expiring = (await client.GetFromJsonAsync<EmploymentContractResponse[]>(Contracts + "/expiring?withinDays=15"))!;
        Assert.Contains(expiring, x => x.Id == active.Id);

        // Renewal supersedes active contract when effective
        var renewalDraft = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts,
            Input("LC-REN", OrganizationSeeder.DefaultEmployeeId, permanent, today, today.AddDays(60), null, null, null) with
            {
                IsPrimary = true, Kind = EmploymentContractKind.Renewal, PreviousContractId = active.Id
            }));
        await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(Contracts + "/" + renewalDraft.Id + "/submit", new ContractVersionInput(renewalDraft.RowVersion)));
        var renewalApproved = await DecideAndDeliverAsync(renewalDraft.Id, ApprovalDecision.Approve);
        using var form3 = new MultipartFormDataContent();
        form3.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nsigned3")), "file", "signed3.pdf");
        form3.Add(new StringContent(Convert.ToBase64String(renewalApproved.RowVersion)), "rowVersion");
        var doc3 = await ReadAsync<ContractAttachmentResponse>(await client.PostAsync(Contracts + "/" + renewalApproved.Id + "/attachments", form3));
        renewalApproved = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + renewalApproved.Id))!;
        await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + renewalApproved.Id + "/confirm-signature",
            new ContractSignatureInput(today, doc3.Id, renewalApproved.RowVersion)));

        await using (var scope = Services.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<EmploymentContractService>();
            await svc.ProcessEffectiveDatesAsync(Company.DefaultId, default);
        }
        var renewal = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + renewalDraft.Id))!;
        var superseded = (await client.GetFromJsonAsync<EmploymentContractResponse>(Contracts + "/" + active.Id))!;
        Assert.Equal("Active", renewal.Status);
        Assert.Equal("Superseded", superseded.Status);
        Assert.Equal(renewal.Id, superseded.SupersededByContractId);

        // Future termination rejected; today termination succeeds
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Contracts + "/" + renewal.Id + "/terminate",
            new ContractTerminationInput(today.AddDays(1), "Future", renewal.RowVersion))).StatusCode);
        var terminated = await ReadAsync<EmploymentContractResponse>(await client.PostAsJsonAsync(
            Contracts + "/" + renewal.Id + "/terminate",
            new ContractTerminationInput(today, "Mutual separation", renewal.RowVersion)));
        Assert.Equal("Terminated", terminated.Status);
        Assert.Equal(today, terminated.TerminationDate);
    }

    [Fact]
    public void ContractLifecycleMigrationsHaveNoPendingModelChanges()
    {
        using var personnel = new PersonnelManagementDbContext(new DbContextOptionsBuilder<PersonnelManagementDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options);
        Assert.False(personnel.Database.HasPendingModelChanges());

        using var approvals = new ApprovalsDbContext(new DbContextOptionsBuilder<ApprovalsDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options);
        Assert.False(approvals.Database.HasPendingModelChanges());
    }

    private static EmploymentContractInput Input(string contractNumber, Guid employeeId, Guid contractTypeId,
        DateOnly startDate, DateOnly? endDate, DateOnly? probationStartDate, DateOnly? probationEndDate,
        string? notes, byte[]? rowVersion = null) =>
        new(contractNumber, employeeId, contractTypeId, startDate, endDate, probationStartDate, probationEndDate,
            notes, rowVersion, IsPrimary: false);

    private async Task<Seed> StartAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(organization);
        var other = new Company { Code = "B", LegalName = "Company B", DisplayName = "Company B" };
        other.Validate();
        var otherDepartment = new Department { CompanyId = other.Id, Code = "OPSB", Name = "Operations B" };
        var otherPosition = new Position { CompanyId = other.Id, Code = "POSB", Title = "Operations Staff B" };
        var otherType = new EmploymentType { CompanyId = other.Id, Code = "PERMB", Name = "Permanent B" };
        var otherStatus = new EmploymentStatus
        {
            CompanyId = other.Id, Code = "ACTB", Name = "Active B", AllowsAccess = true
        };
        otherDepartment.Validate();
        otherPosition.Validate();
        otherType.Validate();
        otherStatus.Validate();
        var active = NewEmployee(Company.DefaultId, "EMP-ACTIVE", "Active", OrganizationSeeder.AdminDepartmentId,
            OrganizationSeeder.ManagerPositionId, OrganizationSeeder.PermanentTypeId,
            OrganizationSeeder.ActiveStatusId);
        active.Validate();
        var archived = NewEmployee(Company.DefaultId, "EMP-ARCHIVED", "Archived", OrganizationSeeder.AdminDepartmentId,
            OrganizationSeeder.ManagerPositionId, OrganizationSeeder.PermanentTypeId,
            OrganizationSeeder.ActiveStatusId);
        archived.Validate();
        archived.Archive(Guid.NewGuid());
        var otherEmployee = NewEmployee(other.Id, "B-EMP-001", "Foreign", otherDepartment.Id, otherPosition.Id,
            otherType.Id, otherStatus.Id);
        otherEmployee.Validate();
        using (organization.BeginSetupScope())
        {
            organization.AddRange(other, otherDepartment, otherPosition, otherType, otherStatus,
                active, archived, otherEmployee);
            await organization.SaveChangesAsync();
        }

        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var seeder = new IdentitySeeder(identity, new PasswordService());
        await seeder.SeedAsync(password);
        await seeder.LinkAdministratorEmployeeAsync(OrganizationSeeder.DefaultEmployeeId);
        await seeder.SeedGrantsAsync();
        Assert.Equal(10, await identity.Permissions.CountAsync(x => x.Code.StartsWith("personnel.")));

        var personnelDb = scope.ServiceProvider.GetRequiredService<PersonnelManagementDbContext>();
        await personnelDb.Database.EnsureCreatedAsync();
        personnelDb.Set<PersonnelCompanyReference>().AddRange(
            new PersonnelCompanyReference { Id = Company.DefaultId, TimeZone = "Asia/Manila" },
            new PersonnelCompanyReference { Id = other.Id, TimeZone = "Asia/Manila" });
        await personnelDb.SaveChangesAsync();
        await new PersonnelReferenceSeeder(personnelDb).SeedAsync([Company.DefaultId, other.Id]);
        var approvalsDb = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        await approvalsDb.Database.EnsureCreatedAsync();

        var client = await LoginAsync();
        Select(client, Company.DefaultId);
        return new Seed(client, other.Id, otherEmployee.Id, archived.Id, active.Id);
    }

    private static Employee NewEmployee(Guid companyId, string number, string firstName, Guid departmentId,
        Guid positionId, Guid employmentTypeId, Guid employmentStatusId) => new()
    {
        CompanyId = companyId,
        EmployeeNumber = number,
        FirstName = firstName,
        LastName = "Employee",
        DepartmentId = departmentId,
        PositionId = positionId,
        EmploymentTypeId = employmentTypeId,
        EmploymentStatusId = employmentStatusId,
        OriginalHireDate = new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
    };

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

    private sealed class MemoryFiles : IFileStorage
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> files = new();
        public async Task SaveAsync(string key, Stream content, CancellationToken ct)
        { using var buffer = new MemoryStream(); await content.CopyToAsync(buffer, ct); files[key] = buffer.ToArray(); }
        public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) =>
            Task.FromResult<Stream?>(files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes, false) : null);
        public Task DeleteAsync(string key, CancellationToken ct) { files.TryRemove(key, out _); return Task.CompletedTask; }
    }

    private sealed record Seed(HttpClient Admin, Guid OtherCompany, Guid OtherEmployeeId, Guid ArchivedEmployeeId,
        Guid ActiveEmployeeId);
}
