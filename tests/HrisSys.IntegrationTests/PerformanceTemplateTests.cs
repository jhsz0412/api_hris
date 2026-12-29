using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Performance.Application;
using Performance.Domain;
using Performance.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class PerformanceTemplateTests
{
    [Fact]
    public void RatingThresholdsMustCoverTheMinimumAndStayWithinTheScale()
    {
        RatingLevel[] levels = [new(1, "Lowest", null), new(5, "Highest", null)];
        Assert.Throws<ArgumentException>(() => new RatingDefinition(levels, [new(2, "Missing minimum")]).Validate());
        Assert.Throws<ArgumentException>(() => new RatingDefinition(levels, [new(1, "Lowest"), new(6, "Outside scale")]).Validate());
        Assert.Throws<ArgumentException>(() => new RatingDefinition(levels, [new(1, "Lowest"), new(1, "Duplicate")]).Validate());
        new RatingDefinition(levels, [new(1, "Lowest"), new(3.5m, "High")]).Validate();
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task PublicationFreezesCompanyReferencesAndSeedDoesNotOverwriteDrafts()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_PerformanceTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var provider = new ServiceCollection().AddPerformance(config)
            .AddSingleton<IPerformanceAccess>(new Access(company)).AddSingleton<IPerformanceDirectory, Directory>()
            .AddSingleton(TimeProvider.System).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PerformanceDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<EvaluationTemplateService>();
        try
        {
            await db.Database.MigrateAsync();
            var seeder = new PerformanceSeeder(db);
            await seeder.SeedAsync([company, other]);
            var starter = Assert.Single(await service.ListAsync(default));
            Assert.Equal(6, (await service.TypesAsync(default)).Length);
            var scale = Assert.Single(await service.ScalesAsync(default));
            var foreignScale = await db.Scales.SingleAsync(x => x.CompanyId == other);
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition with { RatingScaleId = foreignScale.Id }, starter.RowVersion), default));

            var badWeights = starter.Definition.Categories.Select(x => x with { Weight = 10 }).ToArray();
            var invalid = await service.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition with { Categories = badWeights }, starter.RowVersion), default);
            await Assert.ThrowsAsync<ArgumentException>(() => service.PublishAsync(starter.Id, new(invalid.RowVersion), default));
            var valid = await service.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition, invalid.RowVersion), default);
            var published = await service.PublishAsync(starter.Id, new(valid.RowVersion), default);
            Assert.Equal(EvaluationTemplateStatus.Published, published.Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeactivateAsync(starter.Id, new(valid.RowVersion), default));

            await service.SaveScaleAsync(scale.Id, new(scale.Code, "Edited scale", scale.Ratings, scale.RowVersion), default);
            var draft = await service.SaveAsync(starter.Id,
                new(starter.Code, starter.Definition with { Name = "Edited template" }, published.RowVersion), default);
            var revision = Assert.Single(await service.RevisionsAsync(starter.Id, default));
            Assert.Equal(starter.Definition.Name, revision.Definition.Name);
            Assert.Equal(scale.Name, revision.RatingScaleName);
            Assert.Equal(1, draft.PublishedRevision);
            Assert.Equal(EvaluationTemplateStatus.Draft, draft.Status);
            await seeder.SeedAsync([company, other]);
            Assert.Equal("Edited template", Assert.Single(await service.ListAsync(default)).Definition.Name);
            Assert.Equal("Edited scale", Assert.Single(await service.ScalesAsync(default)).Name);
            Assert.Equal(12, await db.Types.CountAsync());
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == company && x.Entity == nameof(EvaluationTemplateRevision)));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Access(Guid company) : IPerformanceAccess
    {
        public PerformanceActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
    }

    private sealed class Directory : IPerformanceDirectory
    {
        public Task<PerformanceApplicability> ApplicabilityAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new PerformanceApplicability([], [], [], []));
        public Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PerformanceEmployment[]> EmploymentsAsync(Guid companyId, DateOnly today, CancellationToken ct) => throw new NotSupportedException();
    }
}
