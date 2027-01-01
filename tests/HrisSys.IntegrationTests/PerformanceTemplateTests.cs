using Microsoft.EntityFrameworkCore;
using System.Text.Json;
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

    [Fact]
    public void ScoringRedistributesExcludedWeightsWithinTheirCategory()
    {
        var company = Guid.NewGuid();
        var type = new EvaluationType(company, "SPECIAL", "Special");
        var scale = new EvaluationRatingScale(company, "FIVE-POINT", "Rating",
            new([new(1, "Low", null), new(3, "Meets", null), new(5, "High", null)],
                [new(1, "Low"), new(3, "Meets"), new(4.5m, "High")]));
        var definition = new EvaluationTemplateDefinition("Quality and delivery", null, type.Id, scale.Id, null, null, null, true, true,
        [
            new("Quality", 67.25m, [new("Accuracy", EvaluationCriterionKind.Competency, null, "Accurate", 70, false),
                new("Documentation", EvaluationCriterionKind.Competency, null, "Complete", 30, false)]),
            new("Delivery", 32.75m, [new("Delivery", EvaluationCriterionKind.Kpi, null, "Timely", 100, false)])
        ]);
        var revision = new EvaluationTemplate(company, "QUALITY", definition).Publish(type, scale, DateTimeOffset.UtcNow);
        SupervisorCriterion[] input = [new(0, 0, 5, false, null, null), new(0, 1, null, true, "Record type excludes documentation", null),
            new(1, 0, 3, false, null, null)];
        var score = EvaluationScoring.Calculate(revision, input);
        Assert.Equal(4.35m, score.Rating);
        Assert.Equal("Meets", score.Classification);
        Assert.Equal(67.25m, score.Criteria[0].EffectiveWeight);
        Assert.Throws<ArgumentException>(() => EvaluationScoring.Calculate(revision, input[..2]));
        Assert.Throws<ArgumentException>(() => EvaluationScoring.Calculate(revision, [input[0] with { Rating = 4 }, input[1], input[2]]));
        Assert.Throws<ArgumentException>(() => EvaluationScoring.Calculate(revision, [input[0], input[1], input[2] with { Rating = null, NotApplicable = true, ExclusionReason = "No applicable metric" }]));
    }

    [Fact]
    public void RatingCohortsSuppressSmallGroupsAndSeparateDifferentScales()
    {
        var period = Guid.NewGuid();
        var department = Guid.NewGuid();
        var scale = JsonSerializer.Serialize(new RatingDefinition([new(1, "Low", null), new(5, "High", null)],
            [new(1, "Low"), new(5, "High")]));
        var other = JsonSerializer.Serialize(new RatingDefinition([new(1, "Low", null), new(10, "High", null)],
            [new(1, "Low"), new(10, "High")]));
        var sample = Enumerable.Range(0, 5).Select(_ =>
            new PerformanceOverviewRating(Guid.NewGuid(), period, "Annual", department, "Operations", "Scale", scale, 5m, "High")).ToArray();
        Assert.Empty(PerformanceHistoryService.Cohorts(sample.Select(x => x with { EmployeeId = sample[0].EmployeeId })));
        Assert.Empty(PerformanceHistoryService.Cohorts([.. sample[..4], sample[4] with { ScaleDefinition = other }]));
        var visible = Assert.Single(PerformanceHistoryService.Cohorts(sample));
        Assert.Equal(5m, visible.Average);
        Assert.Equal(5, Assert.Single(visible.Distribution).Count);
        Assert.Empty(Assert.Single(PerformanceHistoryService.Cohorts([.. sample[..4], sample[4] with { Rating = 2m, Classification = "Low" }])).Distribution);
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
            var templates = (await service.ListAsync(default)).ToDictionary(x => x.Code);
            Assert.Equal(new[] { "ANNUAL-STARTER", "PROBATIONARY-STARTER", "QUARTERLY-STARTER" }, templates.Keys.Order().ToArray());
            var starter = templates["ANNUAL-STARTER"];
            var types = (await service.TypesAsync(default)).ToDictionary(x => x.Code);
            Assert.Equal(6, types.Count);
            var scale = Assert.Single(await service.ScalesAsync(default));
            foreach (var (typeCode, name) in new[] { ("PROBATIONARY", "Probationary Review"), ("QUARTERLY", "Quarterly Check-In") })
            {
                var template = templates[$"{typeCode}-STARTER"];
                Assert.Equal(EvaluationTemplateStatus.Draft, template.Status);
                Assert.Equal(0, template.PublishedRevision);
                Assert.Equal(name, template.Definition.Name);
                Assert.Equal(types[typeCode].Id, template.Definition.EvaluationTypeId);
                Assert.Equal(scale.Id, template.Definition.RatingScaleId);
                template.Definition.Validate(publishing: true);
            }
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
            var probationary = templates["PROBATIONARY-STARTER"];
            await service.DeactivateAsync(probationary.Id, new(probationary.RowVersion), default);
            await seeder.SeedAsync([company, other]);
            var reseeded = (await service.ListAsync(default)).ToDictionary(x => x.Code);
            Assert.Equal(3, reseeded.Count);
            Assert.Equal(6, await db.Templates.CountAsync());
            Assert.Equal("Edited template", reseeded[starter.Code].Definition.Name);
            Assert.Equal(EvaluationTemplateStatus.Inactive, reseeded[probationary.Code].Status);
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
