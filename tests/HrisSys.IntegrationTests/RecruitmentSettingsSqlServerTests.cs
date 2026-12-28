using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class RecruitmentSettingsSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task PipelinesKeepCompanyBoundariesAndRejectStaleWrites()
    {
        const string server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = server + $"HrisSys_RecruitmentTest_{Guid.NewGuid():N}"
        }).Build();
        var companyA = Guid.NewGuid();
        var companyB = Guid.NewGuid();
        var access = new TestAccess(companyA);
        await using var provider = new ServiceCollection().AddRecruitmentInfrastructure(config)
            .AddSingleton<IRecruitmentAccess>(access).BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var db = setup.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([companyA, companyB]);
            await new RecruitmentSeeder(db).SeedAsync([companyA, companyB]);
            Assert.Equal(2, await db.Pipelines.CountAsync());
            Assert.Equal(22, await db.References.CountAsync(x => x.Kind == ReferenceKind.Stage));
            var interviewRepository = setup.ServiceProvider.GetRequiredService<IInterviewRepository>();
            Assert.Empty(await interviewRepository.ListAsync(companyA, null, null, null, null, 0, default));
            Assert.Empty(await interviewRepository.TemplatesAsync(companyA, false, default));
            Assert.False(await interviewRepository.HasConflictAsync(companyA, [Guid.NewGuid()],
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(30), null, default));

            await using var work = provider.CreateAsyncScope();
            var settings = work.ServiceProvider.GetRequiredService<RecruitmentSettingsService>();
            var original = Assert.Single(await settings.ListPipelinesAsync(default));
            var reversed = original.StageIds.Reverse().ToArray();
            var input = new PipelineInput(original.Code, original.Name, null, true, reversed, original.RowVersion);
            var changed = await settings.SavePipelineAsync(original.Id, input, default);
            Assert.Equal(reversed, Assert.Single(await settings.ListPipelinesAsync(default)).StageIds);
            Assert.False(original.RowVersion.SequenceEqual(changed.RowVersion));
            await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SavePipelineAsync(original.Id, input, default));

            var stage = (await settings.ListReferencesAsync(ReferenceKind.Stage, default)).First();
            var deactivation = new ReferenceInput(stage.Code, stage.Name, null, false, stage.SortOrder, stage.RowVersion);
            await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveReferenceAsync(ReferenceKind.Stage, stage.Id, deactivation, default));

            access.CompanyId = companyB;
            Assert.DoesNotContain(stage.Id, Assert.Single(await settings.ListPipelinesAsync(default)).StageIds);
            await Assert.ThrowsAsync<ArgumentException>(() => settings.SavePipelineAsync(null,
                new PipelineInput("OTHER", "Other company", null, true, [stage.Id], null), default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => settings.SavePipelineAsync(original.Id, input, default));
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == companyA && x.Action == "Modified"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class TestAccess(Guid companyId) : IRecruitmentAccess
    {
        public Guid CompanyId { get; set; } = companyId;
        public RecruitmentActor RequireCompany(string permission, bool write) => new(CompanyId, Guid.Empty, null);
    }
}
