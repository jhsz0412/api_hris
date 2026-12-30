using Benefits.Application;
using Benefits.Domain;
using Benefits.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HrisSys.IntegrationTests;

public sealed class BenefitCatalogTests
{
    private static BenefitPlanDefinition ValidDefinition() => new(
        "Health Plan", null, Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 1), null,
        100_000m, 80m, new(BenefitContributionType.None, 0), new(BenefitContributionType.PercentageOfBasicSalary, 5m),
        true, 2, true, null, null);

    [Fact]
    public void PlanDefinitionValidatesAmountsPercentagesAndDates()
    {
        ValidDefinition().Validate(true);
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { CoverageAmount = -1m }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { CoverageAmount = 12.345m }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { CoveragePercentage = 100.01m }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { CoverageAmount = 0m, CoveragePercentage = null }).Validate(false));
        (ValidDefinition() with { CoverageAmount = 0m, CoveragePercentage = null }).Validate(false, requiresCoverageAmount: false);
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { AllowedDependentRelationships = ["Spouse", " spouse "] }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { AllowsDependents = false, MaxDependents = null, AllowedDependentRelationships = ["Spouse"] }).Validate(false));
        (ValidDefinition() with
        {
            AllowsConcurrentCoverage = true, AllowedDependentRelationships = ["Spouse", "Child"],
            EmployerContribution = new(BenefitContributionType.PercentageOfPremium, 5m)
        }).Validate(false);
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { EmployeeContribution = new(BenefitContributionType.None, 10m) }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { EmployeeContribution = new(BenefitContributionType.FixedAmount, 0m) }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { EmployeeContribution = new(BenefitContributionType.PercentageOfBasicSalary, 101m) }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { EffectiveTo = new DateOnly(2025, 12, 31) }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { AllowsDependents = false, MaxDependents = 1 }).Validate(false));
        Assert.Throws<ArgumentException>(() => (ValidDefinition() with { MaxDependents = 21 }).Validate(false));
        Assert.Throws<ArgumentException>(() => new BenefitProvider(Guid.NewGuid(), "P", "Provider", BenefitProviderKind.Hmo,
            null, "not an email", null, null, null));
        Assert.Throws<ArgumentException>(() => new BenefitCategory(Guid.NewGuid(), "bad code", "Category", null, 1));
        Assert.Throws<ArgumentException>(() => new BenefitPlan(Guid.NewGuid(), "PLAN", ValidDefinition() with { Name = "" }));
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task SeedingPublishesFrozenRevisionsAndPreservesCompanyCustomizations()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_BenefitsTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var provider = new ServiceCollection().AddBenefits(config)
            .AddSingleton<IBenefitsAccess>(new Access(company))
            .AddSingleton(TimeProvider.System).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BenefitsDbContext>();
        var catalog = scope.ServiceProvider.GetRequiredService<BenefitCatalogService>();
        var plans = scope.ServiceProvider.GetRequiredService<BenefitPlanService>();
        try
        {
            await db.Database.MigrateAsync();
            var seeder = new BenefitsSeeder(db);
            await seeder.SeedAsync([company, other]);

            Assert.Equal(BenefitsSeeder.DefaultCategoryCount, (await catalog.CategoriesAsync(default)).Length);
            Assert.Equal(BenefitsSeeder.DefaultTypeCount, (await catalog.TypesAsync(default)).Length);
            Assert.Single(await catalog.ProvidersAsync(default));
            var starter = Assert.Single(await plans.ListAsync(default));
            Assert.Equal(BenefitPlanStatus.Draft, starter.Status);
            var options = await plans.OptionsAsync(default);
            var health = options.Categories.Single(x => x.Code == "HEALTH-MEDICAL");
            var hmo = options.Types.Single(x => x.Code == "HMO");
            var foreignCategory = await db.Categories.FirstAsync(x => x.CompanyId == other);

            await Assert.ThrowsAsync<ArgumentException>(() => plans.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition with { CategoryId = foreignCategory.Id }, starter.RowVersion), default));
            await Assert.ThrowsAsync<ArgumentException>(() => catalog.SaveProviderAsync(null,
                new("BAD-EMAIL", "Provider", BenefitProviderKind.Hmo, null, "invalid", null, null, null, true, null), default));
            var invalid = starter.Definition with
            {
                EmployeeContribution = new(BenefitContributionType.PercentageOfBasicSalary, 120m)
            };
            await Assert.ThrowsAsync<ArgumentException>(() => plans.SaveAsync(starter.Id,
                new(starter.Code, invalid, starter.RowVersion), default));

            var edited = await plans.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition with { Name = "Customized HMO" }, starter.RowVersion), default);
            var published = await plans.PublishAsync(starter.Id, new(edited.RowVersion), default);
            Assert.Equal(BenefitPlanStatus.Published, published.Status);
            Assert.Equal(1, published.PublishedRevision);

            await catalog.SaveCategoryAsync(health.Id, new(health.Code, "Renamed Health", health.Description,
                health.SortOrder, health.IsActive, health.RowVersion), default);
            var providerRow = Assert.Single(await catalog.ProvidersAsync(default));
            await catalog.SaveProviderAsync(providerRow.Id, new(providerRow.Code, "Renamed Provider", providerRow.Kind,
                providerRow.ContactPerson, providerRow.Email, providerRow.Phone, providerRow.Address, providerRow.Notes,
                providerRow.IsActive, providerRow.RowVersion), default);
            var draft = await plans.SaveAsync(starter.Id,
                new(starter.Code, published.Definition with { Name = "Draft update" }, published.RowVersion), default);
            Assert.Equal(BenefitPlanStatus.Draft, draft.Status);

            var revision = Assert.Single(await plans.RevisionsAsync(starter.Id, default));
            Assert.Equal(health.Name, revision.CategoryName);
            Assert.Equal("Sample HMO Provider", revision.ProviderName);
            Assert.Equal("Customized HMO", revision.Definition.Name);

            await seeder.SeedAsync([company, other]);
            Assert.Equal(11, await db.Categories.CountAsync(x => x.CompanyId == company));
            Assert.Equal(BenefitsSeeder.DefaultTypeCount, await db.Types.CountAsync(x => x.CompanyId == company));
            Assert.Equal("Draft update", Assert.Single(await plans.ListAsync(default)).Definition.Name);
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == company &&
                x.Entity == nameof(BenefitPlanRevision)));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Access(Guid company) : IBenefitsAccess
    {
        public BenefitsActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
        public BenefitsActor RequireOwn(string permission, bool write = false) => new(company, Guid.NewGuid(), null, false);
    }
}

