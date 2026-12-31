using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class CareersSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task PublicAndInternalApplicationsKeepTheirOwnAccessProofAndReuseAuthorizedDocuments()
    {
        var dbName = $"HrisSys_CareersTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=" + dbName
        }).Build();
        var directory = new Directory();
        var mail = new Mail();
        var clock = new Clock();
        var policy = new Policy();
        await using var provider = new ServiceCollection().AddLogging().AddRecruitmentInfrastructure(config).AddSingleton<ICareersDirectory>(directory)
            .AddSingleton<IRecruitmentAccess>(directory).AddSingleton<ICareerEmail>(mail).AddSingleton<TimeProvider>(clock)
            .AddSingleton<ICareersPolicy>(policy).AddSingleton<ICandidateFileStorage, TestFiles>()
            .AddSingleton<IEmployeeApplicationDocumentSource>(directory).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RecruitmentDbContext>();
        var hostedServices = sp.GetServices<IHostedService>().ToArray();
        try
        {
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([directory.Company, directory.OtherCompany]);
            var date = new DateOnly(2027, 4, 5);
            var now = clock.GetUtcNow().UtcDateTime;
            var pipeline = await db.Pipelines.SingleAsync(x => x.CompanyId == directory.Company);
            var demand = new ManpowerRequest(directory.Company, directory.Employee, now);
            demand.SetDetails(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Support team", 3, date));
            demand.Submit(now);
            demand.Finish(ManpowerStatus.Approved, Guid.NewGuid());
            var vacancy = new Vacancy(demand, Guid.NewGuid(), now);
            vacancy.Configure(new("Support", "Assist customers", "Handle questions", "Customer service", null, null, null, WorkArrangement.Remote,
                null, directory.Employee, directory.Employee, date, date.AddDays(4), pipeline.Id, 3, false));
            vacancy.ChangeStatus(VacancyStatus.Open, date);
            var publicJob = new JobPosting(vacancy, PostingAudience.External, "CAREERS", Guid.NewGuid(), now);
            var secondChannel = new JobPosting(vacancy, PostingAudience.External, "JOB_BOARD", Guid.NewGuid(), now);
            var internalJob = new JobPosting(vacancy, PostingAudience.Internal, "STAFF", Guid.NewGuid(), now);
            var draft = new JobPosting(vacancy, PostingAudience.External, "PRIVATE", Guid.NewGuid(), now);
            foreach (var posting in new[] { publicJob, secondChannel, internalJob }) posting.ChangeStatus(vacancy, PostingStatus.Published, date, now);
            db.AddRange(demand, vacancy, publicJob, secondChannel, internalJob, draft);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var careers = sp.GetRequiredService<CareersService>();
            var publicListing = await careers.PublicJobsAsync("EXAMPLE", "support", WorkArrangement.Remote, 0, default);
            Assert.Equal("Support", Assert.Single(publicListing.Jobs).Title);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => careers.PublicJobAsync("EXAMPLE", internalJob.Id, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => careers.PublicJobAsync("EXAMPLE", draft.Id, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => careers.PublicJobAsync("OTHER", publicJob.Id, default));
            Assert.Equal(internalJob.Id, Assert.Single((await careers.InternalJobsAsync(null, null, 0, default)).Jobs).PostingId);
            policy.Enabled = false;
            Assert.Equal(internalJob.Id, Assert.Single((await careers.InternalJobsAsync(null, null, 0, default)).Jobs).PostingId);
            Assert.Empty(await careers.MyApplicationsAsync(default));
            await careers.InternalOptionsAsync(default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => careers.InternalJobAsync(internalJob.Id, default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => careers.InternalApplyAsync(internalJob.Id,
                new(Guid.NewGuid(), "v1", true, []), default));
            policy.Enabled = true;

            const string emailAddress = "candidate@example.invalid";
            await careers.StartVerificationAsync("EXAMPLE", publicJob.Id, emailAddress, default);
            await careers.StartVerificationAsync("EXAMPLE", publicJob.Id, emailAddress, default);
            var firstCode = Assert.Single(mail.Sent);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => careers.CheckVerificationAsync("EXAMPLE", secondChannel.Id, new(firstCode), default));
            Assert.Equal(emailAddress, (await careers.CheckVerificationAsync("EXAMPLE", publicJob.Id, new(firstCode), default)).Email);

            var input = new CareerApplicationInput(firstCode, null, Guid.NewGuid(), "Jamie", "Example", null, "v1", true);
            var application = await careers.PublicApplyAsync("EXAMPLE", publicJob.Id, input, default);
            var retry = await careers.PublicApplyAsync("EXAMPLE", publicJob.Id, input, default);
            Assert.Equal(application.Reference, retry.Reference);
            var receivedNotice = Assert.Single(await db.ApplicantCommunications.ToArrayAsync());
            Assert.Equal(ApplicantCommunicationType.ApplicationReceived, receivedNotice.Type);
            var verifiedCandidate = await db.Candidates.SingleAsync(x => x.Id == receivedNotice.CandidateId);
            Assert.True(verifiedCandidate.RecruitmentConsent);
            Assert.NotNull(verifiedCandidate.EmailVerifiedAtUtc);
            await Task.WhenAll(hostedServices.Select(service => service.StartAsync(default)));
            Assert.Equal("Application received", await mail.ApplicantUpdateSent.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            // The sender signals before the worker saves the sent time.
            using (var saved = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                while (!await db.ApplicantCommunications.AnyAsync(item => item.SentAtUtc != null, saved.Token))
                    await Task.Delay(50, saved.Token);
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => careers.TrackAsync("EXAMPLE", new(application.AccessCode), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => careers.TrackAsync("OTHER", new(retry.AccessCode), default));
            Assert.Equal("Received", (await careers.TrackAsync("EXAMPLE", new(retry.AccessCode), default)).Status);

            clock.Advance(TimeSpan.FromMinutes(3));
            await careers.StartVerificationAsync("EXAMPLE", secondChannel.Id, emailAddress, default);
            var duplicate = await careers.PublicApplyAsync("EXAMPLE", secondChannel.Id,
                input with { VerificationCode = mail.Sent.Last(), SubmissionKey = Guid.NewGuid() }, default);
            Assert.Equal("Received", (await careers.TrackAsync("EXAMPLE", new(duplicate.AccessCode), default)).Status);
            Assert.Equal(1, await db.JobApplications.CountAsync());
            Assert.Single(await db.ApplicantCommunications.ToArrayAsync());
            Assert.Equal(1, await db.Candidates.CountAsync());
            var externalApplication = await db.JobApplications.SingleAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => careers.UploadPreEmploymentDocumentAsync(
                "EXAMPLE", retry.AccessCode, new(new MemoryStream([1]), 1, "identity.pdf"), default));
            MoveToPreEmployment(externalApplication, clock.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync();
            await careers.UploadPreEmploymentDocumentAsync("EXAMPLE", retry.AccessCode,
                new(new MemoryStream([1, 2, 3]), 3, "identity.pdf"), default);
            var preEmploymentFile = await db.CandidateFiles.SingleAsync();
            Assert.Equal("PreEmployment", preEmploymentFile.Purpose);
            Assert.Equal(externalApplication.CandidateId, preEmploymentFile.CandidateId);
            await careers.RevokeAsync("EXAMPLE", new(retry.AccessCode), default);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => careers.TrackAsync("EXAMPLE", new(retry.AccessCode), default));

            var employeeResult = await careers.InternalApplyAsync(internalJob.Id, new(Guid.NewGuid(), "v1", true, [directory.DocumentId]), default);
            Assert.Equal(employeeResult.Id, Assert.Single(await careers.MyApplicationsAsync(default)).Id);
            Assert.Single(await db.ApplicantCommunications.ToArrayAsync());
            var link = await db.EmployeeApplicationDocuments.SingleAsync();
            Assert.Equal(directory.Employee, link.EmployeeId);
            Assert.Equal(directory.DocumentId, link.DocumentId);
            Assert.Equal(directory.VersionId, link.VersionId);
            var linkedFiles = await sp.GetRequiredService<ICareersRepository>()
                .EmployeeDocumentsAsync(directory.Company, employeeResult.Id, default);
            Assert.Equal(new EmployeeApplicationDocumentLink(directory.Employee, directory.DocumentId,
                directory.VersionId), Assert.Single(linkedFiles));
            var linkedDocumentService = sp.GetRequiredService<EmployeeApplicationDocumentService>();
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                linkedDocumentService.ListAsync(employeeResult.Id, default));
            var trackedApplication = await db.JobApplications.SingleAsync(x => x.Id == employeeResult.Id);
            MoveToPreEmployment(trackedApplication, now);
            await db.SaveChangesAsync();
            var visibleDocuments = await linkedDocumentService.ListAsync(employeeResult.Id, default);
            Assert.Equal(directory.DocumentId, Assert.Single(visibleDocuments).DocumentId);
            var documentContent = await linkedDocumentService.ContentAsync(employeeResult.Id,
                directory.DocumentId, directory.VersionId, default);
            Assert.Equal("Certificate.pdf", documentContent.FileName);
            Assert.Empty(await sp.GetRequiredService<ICareersRepository>()
                .EmployeeDocumentsAsync(directory.OtherCompany, employeeResult.Id, default));
            Assert.Equal("PreEmployment", Assert.Single(await db.CandidateFiles.ToArrayAsync()).Purpose);
            directory.Employee = Guid.NewGuid();
            Assert.Empty(await careers.MyApplicationsAsync(default));

            clock.Advance(TimeSpan.FromDays(31));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => careers.TrackAsync("EXAMPLE", new(duplicate.AccessCode), default));
        }
        finally
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            foreach (var service in hostedServices.Reverse()) await service.StopAsync(timeout.Token);
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Directory : ICareersDirectory, IRecruitmentAccess, IEmployeeApplicationDocumentSource
    {
        public Guid Company { get; } = Guid.NewGuid();
        public Guid OtherCompany { get; } = Guid.NewGuid();
        public Guid Employee { get; set; } = Guid.NewGuid();
        public Guid DocumentId { get; } = Guid.NewGuid();
        public Guid VersionId { get; } = Guid.NewGuid();
        public Task<CareerEmployer?> EmployerAsync(string companyCode, CancellationToken ct) => Task.FromResult<CareerEmployer?>(
            new(companyCode == "OTHER" ? OtherCompany : Company, companyCode, "Example Company", "Asia/Manila"));
        public Task<CareerEmployer?> EmployeeEmployerAsync(Guid companyId, CancellationToken ct) => EmployerAsync("EXAMPLE", ct);
        public Task<CareerLabels> LabelsAsync(Guid companyId, Guid departmentId, Guid employmentTypeId, Guid? locationId, CancellationToken ct) =>
            Task.FromResult(new CareerLabels("Support", "Permanent", null));
        public Task<InternalOpportunityOptions> EmployeeOptionsAsync(RecruitmentActor actor, CancellationToken ct) =>
            Task.FromResult(new InternalOpportunityOptions("Employee", [new(DocumentId, VersionId, "Verified certificate")]));
        public RecruitmentActor RequireCompany(string permission, bool write) => new(Company, Guid.NewGuid(), Employee);
        public Task<EmployeeApplicationDocumentItem> GetAsync(Guid employeeId, Guid documentId, Guid versionId,
            CancellationToken ct) => Task.FromResult(new EmployeeApplicationDocumentItem(documentId, versionId,
            "Government ID", "Certificate.pdf", "application/pdf", 1024, "Verified", null));
        public Task<EmployeeApplicationDocumentContent> ContentAsync(Guid employeeId, Guid documentId, Guid versionId,
            CancellationToken ct) => Task.FromResult(new EmployeeApplicationDocumentContent(
            new MemoryStream([1, 2, 3]), "application/pdf", "Certificate.pdf", 3));
    }

    private static void MoveToPreEmployment(JobApplication application, DateTime now)
    {
        while (application.CurrentStage().Code != "PRE_EMPLOYMENT")
        {
            var current = application.CurrentStage();
            var next = application.NextStage() ?? throw new InvalidOperationException("The pipeline has no pre-employment stage.");
            if (current.Code == "SELECTED") application.BeginOffer(now);
            else if (current.Code == "JOB_OFFER") application.AcceptOffer(now);
            else if (next.Code == "SELECTED") application.Select(now);
            else
            {
                if (current.Code == "SCREENING")
                    application.ReviewScreening("Qualified", application.Screening(), now);
                application.Advance(next.StageId, now);
            }
        }
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = new(2027, 4, 5, 5, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan amount) => now = now.Add(amount);
    }

    private sealed class Policy : ICareersPolicy
    {
        public bool Enabled { get; set; } = true;
        public CareerPolicy? ForCompany(string companyCode) => Enabled ? new("v1", "Fixture privacy notice", true) : null;
    }

    private sealed class Mail : ICareerEmail
    {
        public bool Enabled => true;
        public List<string> Sent { get; } = [];
        public List<string> ApplicantUpdates { get; } = [];
        public TaskCompletionSource<string> ApplicantUpdateSent { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task SendVerificationAsync(string email, string company, Guid postingId, string code, CancellationToken ct)
        {
            Sent.Add(code);
            return Task.CompletedTask;
        }
        public Task<bool> SendApplicantUpdateAsync(string email, string subject, string message, CancellationToken ct)
        {
            ApplicantUpdates.Add(subject);
            ApplicantUpdateSent.TrySetResult(subject);
            return Task.FromResult(true);
        }
        public Task<bool> SendOfferAsync(string email, string company, string offerNumber, DateOnly validThrough,
            string accessCode, CancellationToken ct)
        {
            Sent.Add(accessCode);
            return Task.FromResult(true);
        }
    }

    private sealed class TestFiles : ICandidateFileStorage
    {
        public Task<CandidateStoredFile> SaveAsync(Guid company, Guid candidate, ManpowerUpload upload, CancellationToken ct) =>
            Task.FromResult(new CandidateStoredFile($"recruitment/{company:N}/candidate/{candidate:N}/{Guid.NewGuid():N}.pdf",
                "identity.pdf", "application/pdf", upload.Length, new string('A', 64)));
        public Task<Stream?> OpenAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }
}
