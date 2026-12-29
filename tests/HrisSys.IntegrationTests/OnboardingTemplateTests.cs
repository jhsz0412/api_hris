using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Onboarding.Application;
using Onboarding.Domain;
using Onboarding.Infrastructure;
using Onboarding.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class OnboardingTemplateTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task SeedPreservesEditsAndTemplatesRejectForeignReferencesAndStaleVersions()
    {
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OnboardTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        await using var provider = new ServiceCollection().AddOnboarding(config)
            .AddSingleton<IOnboardingAccess>(new Access(company)).AddSingleton<IOnboardingDirectory, Directory>().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<TemplateService>();
        try
        {
            await db.Database.MigrateAsync();
            var seeder = new OnboardingSeeder(db);
            await seeder.SeedAsync([company, other]);
            var original = Assert.Single(await service.ListAsync(default));
            var input = new TemplateInput("Company checklist", null, null, null, true, true,
                original.Tasks.Reverse().ToArray(), original.RowVersion);
            var updated = await service.SaveAsync(original.Id, input, default);
            Assert.Equal(2, updated.Revision);
            Assert.Equal(original.Tasks.Last(), updated.Tasks.First());
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(original.Id, input, default));
            var foreign = await db.Templates.SingleAsync(x => x.CompanyId == other);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(foreign.Id, input, default));
            await seeder.SeedAsync([company, other]);
            Assert.Equal("Company checklist", Assert.Single(await service.ListAsync(default)).Name);
            Assert.Equal(2, await db.Templates.CountAsync());
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == company && x.Action == "Modified"));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
                input with { IsDefault = false, DepartmentId = Guid.NewGuid() }, default));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Access(Guid company) : IOnboardingAccess
    {
        public OnboardingActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
    }

    private sealed class Directory : IOnboardingDirectory
    {
        public Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct) => Task.FromResult(
            new TemplateOptions([], [], [], [], []));
    }
}
