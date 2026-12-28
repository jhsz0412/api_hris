using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class CandidateSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task DueRetentionDisposesEligibleProfilesAndFilesButHonorsHoldsAndActiveApplications()
    {
        var dbName = "HrisSys_CandidateRetentionTest_" + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=" + dbName
        }).Build();
        var access = new TestAccess();
        var files = new TestFiles();
        var today = new DateOnly(2027, 3, 1);
        var businessDates = new VacancyDates { Today = today };
        var clock = new FrozenTimeProvider(new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero));
        await using var provider = new ServiceCollection().AddRecruitmentInfrastructure(config).AddSingleton<TimeProvider>(clock)
            .AddSingleton<IRecruitmentAccess>(access).AddSingleton<ICandidateEmploymentDirectory, Employees>()
            .AddSingleton<IVacancyDirectory>(businessDates).AddSingleton<ICandidateFileStorage>(files).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RecruitmentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([access.Company]);
            var pipeline = await db.Pipelines.SingleAsync(x => x.CompanyId == access.Company);
            var request = new ManpowerRequest(access.Company, Guid.NewGuid(), clock.GetUtcNow().UtcDateTime);
            request.SetDetails(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
                "Retention test demand.", 3, today));
            request.Submit(clock.GetUtcNow().UtcDateTime);
            request.Finish(ManpowerStatus.Approved, Guid.NewGuid());
            var vacancy = new Vacancy(request, Guid.NewGuid(), clock.GetUtcNow().UtcDateTime);
            var hiringManager = Guid.NewGuid();
            vacancy.Configure(new("Support associate", "Provide customer support.", "Resolve incoming support cases.",
                "Customer service experience.", null, null, null, WorkArrangement.Remote, null, hiringManager, hiringManager,
                today, today.AddDays(2), pipeline.Id, 3, false));
            vacancy.ChangeStatus(VacancyStatus.Open, today);
            db.AddRange(request, vacancy);
            await db.SaveChangesAsync();

            var candidates = sp.GetRequiredService<CandidateService>();
            var due = await Create("Due", "due@example.invalid");
            due = await candidates.ConsentAsync(due.Summary.Id,
                new("v1", true, false, "Consent recorded for the application.", due.Summary.RowVersion), default);
            await candidates.ApplyAsync(due.Summary.Id, new(vacancy.Id, Guid.NewGuid()), default);
            var disposedApplication = await db.JobApplications.SingleAsync(x => x.CandidateId == due.Summary.Id);
            var reasonId = Guid.NewGuid();
            disposedApplication.End(ApplicationOutcome.Withdrawn, reasonId, clock.GetUtcNow().UtcDateTime);
            var questionId = Guid.NewGuid();
            disposedApplication.CaptureScreening(new(
                [new(questionId, "Contact details", false)], [], [new(questionId, "Sensitive applicant response")]));
            db.ApplicationActivities.Add(new(Guid.NewGuid(), access.Company, disposedApplication.Id,
                "Application withdrawn", null, null, ApplicationOutcome.Withdrawn, reasonId, null,
                "Sensitive recruiter note", Guid.NewGuid(), clock.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync();
            due = await candidates.GetAsync(due.Summary.Id, default);
            due = await candidates.RetentionAsync(due.Summary.Id,
                new(today, false, "Retention period concluded.", due.Summary.RowVersion), default);
            await candidates.AddNoteAsync(due.Summary.Id, new("Private profile note.", false), default);
            await using (var stream = new MemoryStream([1, 2, 3]))
                await candidates.UploadAsync(due.Summary.Id, "Resume", due.Summary.RowVersion,
                    new(stream, stream.Length, "resume.pdf"), default);
            due = await candidates.GetAsync(due.Summary.Id, default);
            due = await candidates.RetentionAsync(due.Summary.Id,
                new(today, false, "Retention period concluded.", due.Summary.RowVersion), default);

            var held = await Create("Held", "held@example.invalid");
            await candidates.RetentionAsync(held.Summary.Id,
                new(today, true, "Legal hold remains active.", held.Summary.RowVersion), default);

            var active = await Create("Active", "active@example.invalid");
            active = await candidates.ConsentAsync(active.Summary.Id,
                new("v1", true, false, "Consent recorded for the application.", active.Summary.RowVersion), default);
            await candidates.ApplyAsync(active.Summary.Id, new(vacancy.Id, Guid.NewGuid()), default);
            active = await candidates.GetAsync(active.Summary.Id, default);
            await candidates.RetentionAsync(active.Summary.Id,
                new(today, false, "Retention date reached.", active.Summary.RowVersion), default);
            var pipelineRows = await sp.GetRequiredService<IApplicationPipelineRepository>().ListAsync(
                access.Company, null, new(null, null, null, null, null, null, false, 0), null, null, default);
            Assert.Contains(pipelineRows, row => row.Application.CandidateId == active.Summary.Id);

            var linkedSource = await Create("Linked source", "linked-source@example.invalid");
            linkedSource = await candidates.RetentionAsync(linkedSource.Summary.Id,
                new(today.AddDays(1), false, "Merged source retention date.", linkedSource.Summary.RowVersion), default);
            var linkedCanonical = await Create("Linked canonical", "linked-canonical@example.invalid");
            linkedCanonical = await candidates.RetentionAsync(linkedCanonical.Summary.Id,
                new(today, false, "Canonical retention date.", linkedCanonical.Summary.RowVersion), default);
            linkedCanonical = await candidates.MergeAsync(linkedSource.Summary.Id,
                new(linkedCanonical.Summary.Id, "Verified duplicate identity from intake records.",
                    linkedSource.Summary.RowVersion, linkedCanonical.Summary.RowVersion), default);

            await sp.GetRequiredService<CandidateDataDisposalProcessor>().ProcessDueAsync(default);
            Assert.False((await db.Candidates.SingleAsync(x => x.Id == linkedCanonical.Summary.Id)).DataDisposed);
            Assert.False((await db.Candidates.SingleAsync(x => x.Id == linkedSource.Summary.Id)).DataDisposed);
            businessDates.Today = today.AddDays(1);
            await sp.GetRequiredService<CandidateDataDisposalProcessor>().ProcessDueAsync(default);

            var disposed = await candidates.GetAsync(due.Summary.Id, default);
            Assert.Equal("Disposed", disposed.Summary.Disposition);
            Assert.Null(disposed.Profile.FirstName);
            Assert.Null(disposed.Profile.Email);
            Assert.Empty(disposed.Files);
            Assert.Empty(disposed.Notes);
            Assert.All(disposed.History, entry => Assert.Null(entry.Reason));
            Assert.Null((await db.JobApplications.SingleAsync(x => x.Id == disposedApplication.Id))
                .Screening().Answers.Single().Answer);
            Assert.All(await db.ApplicationActivities.Where(x => x.ApplicationId == disposedApplication.Id).ToArrayAsync(),
                entry => Assert.Null(entry.Note));
            Assert.Equal(0, files.Count);
            Assert.True((await db.Candidates.SingleAsync(x => x.Id == due.Summary.Id)).DataDisposed);
            Assert.True((await db.Candidates.SingleAsync(x => x.Id == linkedCanonical.Summary.Id)).DataDisposed);
            Assert.True((await db.Candidates.SingleAsync(x => x.Id == linkedSource.Summary.Id)).DataDisposed);
            Assert.False((await db.Candidates.SingleAsync(x => x.Id == held.Summary.Id)).DataDisposed);
            Assert.False((await db.Candidates.SingleAsync(x => x.Id == active.Summary.Id)).DataDisposed);

            Task<CandidateResponse> Create(string first, string email) => candidates.SaveAsync(null,
                new(Guid.NewGuid(), null, new(first, "Example", email, null, null, null, null), null), default);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task CandidateMergePreservesApplicationAndFileOriginsAndRemainsCompanyScoped()
    {
        var dbName = "HrisSys_CandidateTest_" + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=" + dbName
        }).Build();
        var access = new TestAccess();
        var files = new TestFiles();
        await using var provider = new ServiceCollection().AddRecruitmentInfrastructure(config).AddSingleton<TimeProvider>(TimeProvider.System)
            .AddSingleton<IRecruitmentAccess>(access).AddSingleton<ICandidateEmploymentDirectory, Employees>()
            .AddSingleton<IVacancyDirectory, VacancyDates>().AddSingleton<ICandidateFileStorage>(files).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RecruitmentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            var company = access.Company;
            var otherCompany = Guid.NewGuid();
            await new RecruitmentSeeder(db).SeedAsync([company, otherCompany]);
            var pipeline = await db.Pipelines.SingleAsync(x => x.CompanyId == company);
            var day = new DateOnly(2027, 3, 1);
            var now = DateTime.UtcNow;
            var reviewer = Guid.NewGuid();
            var demand = new ManpowerRequest(company, reviewer, now);
            demand.SetDetails(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
                "Increase support capacity.", 2, day));
            demand.Submit(now);
            demand.Finish(ManpowerStatus.Approved, Guid.NewGuid());
            var vacancy = new Vacancy(demand, Guid.NewGuid(), now);
            vacancy.Configure(new("Support associate", "Provide customer support.", "Resolve incoming support cases.", "Customer service experience.",
                null, null, null, WorkArrangement.Remote, null, reviewer, reviewer, day, day.AddDays(2), pipeline.Id, 2, false));
            vacancy.ChangeStatus(VacancyStatus.Open, day);
            db.AddRange(demand, vacancy);
            await db.SaveChangesAsync();

            var candidates = sp.GetRequiredService<CandidateService>();
            var source = await Create("Jamie", "jamie@example.invalid");
            var target = await Create("James", " JAMIE@example.invalid ");
            access.Company = otherCompany;
            var other = await Create("Other", "JAMIE@example.invalid");
            await Assert.ThrowsAsync<KeyNotFoundException>(() => candidates.GetAsync(source.Summary.Id, default));
            access.Company = company;
            var match = Assert.Single(await candidates.DuplicatesAsync(source.Summary.Id, default));
            Assert.Equal(target.Summary.Id, match.Candidate.Id);
            Assert.NotEqual(other.Summary.Id, match.Candidate.Id);
            Assert.True(match.EmailMatch);

            source = await candidates.ConsentAsync(source.Summary.Id, new("v1", true, true, "Consent recorded at intake.", source.Summary.RowVersion), default);
            var category = (await candidates.OptionsAsync(default)).TalentCategories.First().Id;
            source = await candidates.TalentAsync(source.Summary.Id, new(category, CandidateAvailability.Available, ["Support", "support"], source.Summary.RowVersion), default);
            var talent = Assert.Single(await candidates.ListAsync(new("Support", null, category, null, true, false, 0), default));
            Assert.Equal(source.Summary.Id, talent.Id);
            await candidates.AddNoteAsync(source.Summary.Id, new("Confidential note fixture.", true), default);
            await using (var content = new MemoryStream([1, 2, 3]))
                await candidates.UploadAsync(source.Summary.Id, "Resume", source.Summary.RowVersion, new(content, content.Length, "resume.pdf"), default);
            source = await candidates.GetAsync(source.Summary.Id, default);
            await using (var duplicate = new MemoryStream([1, 2, 3]))
                await Assert.ThrowsAsync<InvalidOperationException>(() => candidates.UploadAsync(source.Summary.Id, "Resume", source.Summary.RowVersion,
                    new(duplicate, duplicate.Length, "duplicate.pdf"), default));
            Assert.Equal(1, files.Count);
            var application = await candidates.ApplyAsync(source.Summary.Id, new(vacancy.Id, Guid.NewGuid()), default);
            Assert.Equal("Applied", application.Stage);
            await Assert.ThrowsAsync<InvalidOperationException>(() => candidates.ApplyAsync(source.Summary.Id, new(vacancy.Id, Guid.NewGuid()), default));

            target = await candidates.RetentionAsync(target.Summary.Id, new(day.AddYears(1), true, "Legal hold fixture.", target.Summary.RowVersion), default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => candidates.MergeAsync(source.Summary.Id,
                new(target.Summary.Id, "Same person verified from intake records.", source.Summary.RowVersion, target.Summary.RowVersion), default));
            target = await candidates.RetentionAsync(target.Summary.Id, new(day.AddYears(1), false, "Hold released.", target.Summary.RowVersion), default);
            access.Confidential = false;
            var reconciled = await candidates.MergeAsync(source.Summary.Id,
                new(target.Summary.Id, "Same person verified from intake records.", source.Summary.RowVersion, target.Summary.RowVersion), default);
            Assert.Empty(reconciled.Notes);
            Assert.Equal(application.Id, Assert.Single(reconciled.Applications).Id);
            Assert.Equal(source.Summary.Id, Assert.Single(reconciled.Files).OriginalCandidateId);
            Assert.Equal(source.Summary.Id, (await db.JobApplications.SingleAsync()).OriginalCandidateId);
            Assert.Equal("Merged", (await candidates.GetAsync(source.Summary.Id, default)).Summary.Disposition);

            Task<CandidateResponse> Create(string first, string email) => candidates.SaveAsync(null,
                new(Guid.NewGuid(), null, new(first, "Example", email, null, null, null, null), null), default);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestAccess : IRecruitmentAccess
    {
        public Guid Company { get; set; } = Guid.NewGuid();
        public bool Confidential { get; set; } = true;
        public RecruitmentActor RequireCompany(string permission, bool write) => new(Company, Guid.NewGuid(), null);
        public bool HasCompanyPermission(Guid companyId, string permission) => Confidential ||
            permission is not (RecruitmentPermissions.CandidateNotesManage or RecruitmentPermissions.CandidateNotesRead);
    }

    private sealed class Employees : ICandidateEmploymentDirectory
    {
        public Task<CandidateEmploymentOption[]> EmployeesAsync(Guid company, Guid[]? ids, CancellationToken ct) => Task.FromResult<CandidateEmploymentOption[]>([]);
    }

    private sealed class VacancyDates : IVacancyDirectory
    {
        public DateOnly Today { get; set; } = new(2027, 3, 1);
        public Task<VacancyDirectoryOptions> OptionsAsync(RecruitmentActor actor, CancellationToken ct) => throw new NotSupportedException();
        public Task<DateOnly> BusinessDateAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Today);
    }

    private sealed class FrozenTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestFiles : ICandidateFileStorage
    {
        private readonly HashSet<string> keys = [];
        public int Count => keys.Count;

        public Task<CandidateStoredFile> SaveAsync(Guid company, Guid candidate, ManpowerUpload upload, CancellationToken ct)
        {
            var key = Guid.NewGuid().ToString("N");
            keys.Add(key);
            return Task.FromResult(new CandidateStoredFile(key, upload.FileName, "application/pdf", upload.Length, new string('A', 64)));
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(keys.Contains(key) ? new MemoryStream([1, 2, 3]) : null);

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            keys.Remove(key);
            return Task.CompletedTask;
        }
    }
}
