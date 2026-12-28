using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class VacancySqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task VacancyAllocationIsConcurrentAndPostingsShareTheSameDemand()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_VacancyTest_" + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var directory = new TestDirectory();
        var access = new TestAccess();
        await using var provider = new ServiceCollection().AddRecruitmentInfrastructure(config)
            .AddSingleton<TimeProvider>(TimeProvider.System).AddSingleton<IRecruitmentAccess>(access)
            .AddSingleton<IVacancyDirectory>(directory).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RecruitmentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([access.Company]);
            var now = DateTime.UtcNow;
            var request = new ManpowerRequest(access.Company, directory.Employee, now);
            request.SetDetails(new(directory.Department, directory.Position, directory.Type, Guid.NewGuid(), Guid.NewGuid(), null,
                "Approved staffing increase.", 2, directory.Today));
            request.SetCompensation(100, 200, "PHP");
            request.Submit(now);
            request.Finish(ManpowerStatus.Approved, Guid.NewGuid());
            db.ManpowerRequests.Add(request);
            await db.SaveChangesAsync();

            var service = sp.GetRequiredService<VacancyService>();
            var options = await service.OptionsAsync(default);
            var approved = Assert.Single(options.Requisitions);
            Assert.Equal(2, approved.Available);
            var content = new VacancyContent("Customer support", "Support our customers.", "Handle customer inquiries.", "Relevant experience.",
                null, null, null, WorkArrangement.Remote, null, directory.Employee, directory.Employee, directory.Today, directory.Today.AddDays(7),
                Assert.Single(options.Pipelines).Id, 2, true);
            var input = new VacancyInput(approved.Id, Guid.NewGuid(), content, null);
            async Task<VacancyResponse?> AllocateAsync(VacancyInput value)
            {
                await using var work = provider.CreateAsyncScope();
                try { return await work.ServiceProvider.GetRequiredService<VacancyService>().SaveAsync(null, value, default); }
                catch (InvalidOperationException error) when (error.Message.Contains("approved positions") || error.Message.Contains("concurrently")) { return null; }
            }
            var first = AllocateAsync(input);
            var secondInput = input with { CreationKey = Guid.NewGuid() };
            var second = AllocateAsync(secondInput);
            var allocation = Assert.Single((await Task.WhenAll(first, second)).OfType<VacancyResponse>());
            var replay = await service.SaveAsync(null, await first is not null ? input : secondInput, default);
            Assert.Equal(allocation.Summary.Id, replay.Summary.Id);
            Assert.Equal(0, Assert.Single((await service.OptionsAsync(default)).Requisitions).Available);

            var external = await service.CreatePostingAsync(new(allocation.Summary.Id, PostingAudience.External, "CAREERS", Guid.NewGuid()), default);
            var internalPost = await service.CreatePostingAsync(new(allocation.Summary.Id, PostingAudience.Internal, "STAFF", Guid.NewGuid()), default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangePostingAsync(external.Id, new(PostingStatus.Published, external.RowVersion), default));
            var opened = await service.ChangeStatusAsync(allocation.Summary.Id, new(VacancyStatus.Open, allocation.RowVersion), default);
            var live = await service.ChangePostingAsync(external.Id, new(PostingStatus.Published, external.RowVersion), default);
            Assert.True((await service.PreviewAsync(live.Id, default)).CurrentlyVisible);
            Assert.Equal(internalPost.VacancyId, live.VacancyId);
            Assert.NotNull((await service.PreviewAsync(live.Id, default)).Compensation);

            access.CanSeeCompensation = false;
            Assert.Null((await service.PreviewAsync(live.Id, default)).Compensation);
            var paused = await service.ChangeStatusAsync(opened.Summary.Id, new(VacancyStatus.OnHold, opened.RowVersion), default);
            Assert.False((await service.PreviewAsync(live.Id, default)).CurrentlyVisible);
            Assert.Equal("OnHold", paused.Summary.Status);
            access.Company = Guid.NewGuid();
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.PreviewAsync(live.Id, default));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestAccess : IRecruitmentAccess
    {
        public Guid Company { get; set; } = Guid.NewGuid();
        public bool CanSeeCompensation { get; set; } = true;
        public RecruitmentActor RequireCompany(string permission, bool write) => new(Company, Guid.NewGuid(), null);
        public bool HasCompanyPermission(Guid companyId, string permission) => CanSeeCompensation;
    }

    private sealed class TestDirectory : IVacancyDirectory
    {
        public Guid Department { get; } = Guid.NewGuid();
        public Guid Position { get; } = Guid.NewGuid();
        public Guid Type { get; } = Guid.NewGuid();
        public Guid Employee { get; } = Guid.NewGuid();
        public DateOnly Today { get; } = new(2027, 2, 1);

        public Task<VacancyDirectoryOptions> OptionsAsync(RecruitmentActor actor, CancellationToken ct) => Task.FromResult<VacancyDirectoryOptions>(
            new([new(Department, "Service")], [new(Department, Position, "Support")], [new(Type, "Permanent")], [new(Employee, "Recruiter")], [], Today));
        public Task<DateOnly> BusinessDateAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Today);
    }
}
