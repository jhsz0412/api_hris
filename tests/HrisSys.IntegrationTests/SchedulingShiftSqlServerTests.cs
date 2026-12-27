using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Scheduling.Application;
using Scheduling.Domain;
using Scheduling.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class SchedulingShiftSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ShiftEditsPreservePriorRevisionsAndRejectStaleAndCrossCompanyWrites()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_SchedulingTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddOrganizationInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        services.AddScoped<TestScope>();
        services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<ISchedulingAccess>(sp => sp.GetRequiredService<TestScope>());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var organization = sp.GetRequiredService<OrganizationDbContext>();
        var database = sp.GetRequiredService<SchedulingDbContext>();

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            var second = new Company { Code = "OTHER", LegalName = "Other Company", DisplayName = "Other Company" };
            using (organization.BeginSetupScope())
            {
                organization.Companies.Add(second);
                await organization.SaveChangesAsync();
            }
            await database.Database.MigrateAsync();
            var service = sp.GetRequiredService<ShiftService>();
            var input = new ShiftInput("night", "Night shift", new(22, 0), new(6, 0), 1, true, [new(120, 150, false)], null);
            var created = await service.SaveAsync(null, input, default);
            var updated = await service.SaveAsync(created.Id, input with { EndTime = new(5, 0), RowVersion = created.RowVersion }, default);
            Assert.Equal(2, updated.Version);
            Assert.Equal(390, updated.ExpectedMinutes);
            Assert.Equal(new TimeOnly(6, 0), (await database.Shifts.SingleAsync(shift => shift.Id == created.RevisionId)).EndTime);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(created.Id, input with { RowVersion = created.RowVersion }, default));
            Assert.Equal(390, (await service.ResolveAsync(created.Id, new(2027, 1, 4), default)).ExpectedMinutes);

            sp.GetRequiredService<TestScope>().Selected = second.Id;
            Assert.Empty(await service.ListAsync(default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(created.Id, input with { RowVersion = updated.RowVersion }, default));
            Assert.Equal(1, (await service.SaveAsync(null, input, default)).Version);
        }
        finally { await database.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestScope : ISchedulingAccess, ICompanyContext
    {
        public Guid Selected { get; set; } = Company.DefaultId;
        public Guid? CompanyId => Selected;
        public bool CanReadCompany(Guid id) => id == Selected;
        public bool CanWriteCompany(Guid id) => id == Selected;
        public SchedulingActor Require(string permission, bool write) => new(Selected, Guid.Empty, null);
    }
}
