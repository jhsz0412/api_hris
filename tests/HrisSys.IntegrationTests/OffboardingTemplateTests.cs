using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Offboarding.Application;
using Offboarding.Domain;
using Offboarding.Infrastructure;
using Offboarding.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class OffboardingTemplateTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task TemplatesAreScopedAndSetupPreservesCompanyEdits()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company)).AddSingleton<IOffboardingDirectory, Directory>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OffboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<TemplateService>();
        try
        {
            await db.Database.MigrateAsync();
            var seeder = new OffboardingSeeder(db);
            await seeder.SeedAsync([company, other]);
            var baseline = Assert.Single(await service.ListAsync(default));
            var input = new TemplateInput("Company clearance", null, null, null, null, true, true,
                baseline.Tasks.Reverse().ToArray(), baseline.RowVersion);
            var updated = await service.SaveAsync(baseline.Id, input, default);
            Assert.Equal(2, updated.Revision);
            Assert.Equal(baseline.Tasks.Last(), updated.Tasks.First());
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(baseline.Id, input, default));
            var foreign = await db.Templates.SingleAsync(x => x.CompanyId == other);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(foreign.Id, input, default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
                input with { IsDefault = false, SeparationReasonId = Guid.NewGuid() }, default));
            await seeder.SeedAsync([company, other]);
            Assert.Equal(updated.Name, Assert.Single(await service.ListAsync(default)).Name);
            Assert.Equal(2, await db.Templates.CountAsync());
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == company && x.Action == "Modified"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Access(Guid company) : IOffboardingAccess
    {
        public OffboardingActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
        public bool Has(string permission, bool write) => true;
    }

    private sealed class Directory : IOffboardingDirectory
    {
        public Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new TemplateOptions([], [], [], [], [], []));
        public Task<Choice[]> DepartmentsAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(Array.Empty<Choice>());
    }
}
