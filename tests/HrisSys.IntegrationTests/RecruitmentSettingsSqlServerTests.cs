using Approvals.Application;
using Approvals.Domain;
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
        await using var provider = new ServiceCollection().AddSingleton(TimeProvider.System).AddRecruitmentInfrastructure(config)
            .AddSingleton<IRecruitmentAccess>(access).BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var db = setup.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([companyA, companyB]);
            Assert.Equal(2, await db.Pipelines.CountAsync());
            Assert.Equal(22, await db.References.CountAsync(x => x.Kind == ReferenceKind.Stage));
            Assert.Equal(18, await db.References.CountAsync(x => x.Kind == ReferenceKind.AssessmentType ||
                x.Kind == ReferenceKind.VerificationType));
            var interviewRepository = setup.ServiceProvider.GetRequiredService<IInterviewRepository>();
            Assert.Empty(await interviewRepository.ListAsync(companyA, null, null, null, null, 0, default));
            var interviewTypes = (await db.References.Where(x => x.CompanyId == companyA && x.Kind == ReferenceKind.InterviewType)
                .ToArrayAsync()).ToDictionary(x => x.Code);
            var scorecards = await interviewRepository.TemplatesAsync(companyA, false, default);
            Assert.Equal(3, scorecards.Length);
            Assert.Equal(new[] { "HR Screening", "Panel Interview", "Technical Interview" },
                scorecards.Select(x => x.Name).Order().ToArray());
            foreach (var (name, typeCode) in new[]
                { ("HR Screening", "HR"), ("Technical Interview", "TECHNICAL"), ("Panel Interview", "PANEL") })
            {
                var template = scorecards.Single(x => x.Name == name);
                Assert.Equal(interviewTypes[typeCode].Id, template.TypeId);
                Assert.True(template.IsActive);
                Assert.Equal(3, template.Competencies().Length);
                Assert.All(template.Competencies(), item => Assert.False(string.IsNullOrWhiteSpace(item.Name)));
            }
            var customized = await db.InterviewScorecardTemplates.SingleAsync(x => x.CompanyId == companyA && x.Name == "HR Screening");
            customized.Configure(customized.Name, customized.TypeId, customized.Competencies(), false);
            await db.SaveChangesAsync();
            await new RecruitmentSeeder(db).SeedAsync([companyA, companyB]);
            Assert.Equal(3, await db.InterviewScorecardTemplates.CountAsync(x => x.CompanyId == companyA));
            Assert.Equal(6, await db.InterviewScorecardTemplates.CountAsync());
            Assert.False((await db.InterviewScorecardTemplates.AsNoTracking()
                .SingleAsync(x => x.CompanyId == companyA && x.Name == "HR Screening")).IsActive);
            Assert.False(await interviewRepository.HasConflictAsync(companyA, [Guid.NewGuid()],
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(30), null, default));
            var assessmentRepository = setup.ServiceProvider.GetRequiredService<IRecruitmentAssessmentRepository>();
            Assert.Empty(await assessmentRepository.AssessmentsAsync(companyA, new(0, null), default));
            Assert.Null(await assessmentRepository.AssessmentDetailAsync(companyA, Guid.NewGuid(), default));
            Assert.Empty(await assessmentRepository.VerificationsAsync(companyA, new(0, null), default));
            Assert.Null(await assessmentRepository.VerificationDetailAsync(companyA, Guid.NewGuid(), default));
            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            var pipeline = await db.Pipelines.Include(x => x.Stages).SingleAsync(x => x.CompanyId == companyA);
            var references = await db.References.Where(x => x.CompanyId == companyA).ToArrayAsync();
            var configuredStages = pipeline.Stages.OrderBy(item => item.Position)
                .Select(item => references.Single(reference => reference.Id == item.StageId)).ToArray();
            pipeline.Configure(pipeline.Name, pipeline.Description, pipeline.IsActive, configuredStages, true);
            await db.SaveChangesAsync();
            var assessmentApplication = CreateApplication(db, companyA, pipeline, references, "ASSESSMENT", today, now);
            var verificationApplication = CreateApplication(db, companyA, pipeline, references, "BACKGROUND_VERIFICATION", today, now);
            var selectionApplication = CreateApplication(db, companyA, pipeline, references,
                "BACKGROUND_VERIFICATION", today, now, true);
            var assessmentType = references.Single(x => x.Kind == ReferenceKind.AssessmentType && x.Code == "TECHNICAL");
            var verificationType = references.Single(x => x.Kind == ReferenceKind.VerificationType && x.Code == "EMPLOYMENT");
            var assessment = new CandidateAssessment(companyA, assessmentApplication.Id, assessmentType.Id, null,
                "Complete the practical task.", today, today.AddDays(2), 100, 70, Guid.NewGuid(), now);
            var verification = new CandidateVerification(companyA, verificationApplication.Id, verificationType.Id,
                Guid.NewGuid(), Guid.NewGuid(), now);
            var assessmentAttachment = new CandidateAssessmentAttachment(companyA, assessment.Id,
                assessmentApplication.CandidateId, Guid.NewGuid(), "result.pdf", "application/pdf", 10,
                "recruitment/private/result.pdf", new string('a', 64), now);
            var verificationAttachment = new CandidateVerificationAttachment(companyA, verification.Id,
                verificationApplication.CandidateId, Guid.NewGuid(), "evidence.pdf", "application/pdf", 10,
                "recruitment/private/evidence.pdf", new string('b', 64), now);
            db.CandidateAssessments.Add(assessment);
            db.CandidateVerifications.Add(verification);
            db.CandidateAssessmentAttachments.Add(assessmentAttachment);
            db.CandidateVerificationAttachments.Add(verificationAttachment);
            await db.SaveChangesAsync();
            Assert.True(selectionApplication.SelectionApprovalRequired);
            Assert.True(selectionApplication.CanSelect());
            var selection = new CandidateSelection(companyA, selectionApplication.Id, Guid.NewGuid(), now);
            selection.Configure(CandidateSelectionRole.Primary, CandidateSelectionRecommendation.Recommend,
                CandidateSelectionRecommendation.Recommend, "The documented evidence meets the job criteria.",
                today.AddDays(15), 75000, "USD", Guid.NewGuid(), now);
            var selectionRequest = Guid.NewGuid();
            selection.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, now);
            selection.AttachApproval(selectionRequest, 1);
            db.CandidateSelections.Add(selection);
            db.CandidateSelectionHistories.Add(new CandidateSelectionHistory(Guid.NewGuid(), companyA, selection.Id,
                selection.ApplicationId, "Submitted for final selection approval", selection.Role, selection.Status,
                selection.RecruiterRecommendation, selection.HiringManagerRecommendation, selection.Justification,
                selection.ProposedStartDate, selection.ProposedCompensation, selection.Currency, null,
                selection.SubmittedByUserId, selection.ApprovalRequestId, now));
            var selectionEvent = Guid.NewGuid();
            await db.SaveChangesAsync();
            var selectionHandler = setup.ServiceProvider.GetServices<IApprovalOutcomeHandler>()
                .Single(item => item.ApplicationTypeCode == CandidateSelectionApprovalRegistration.Code);
            var selectionOutcome = new ApprovalOutcomeV1(selectionEvent, companyA,
                CandidateSelectionApprovalRegistration.Code, selection.Id, selection.ApplicantEmployeeId!.Value,
                selectionRequest, selection.SubmissionKey!.Value, ApprovalOutcome.Approved, now.AddHours(1));
            await selectionHandler.ApplyAsync(selectionOutcome, default);
            await selectionHandler.ApplyAsync(selectionOutcome, default);
            var selectionRepository = setup.ServiceProvider.GetRequiredService<IRecruitmentSelectionRepository>();
            var persistedSelection = Assert.Single(await selectionRepository.ListAsync(companyA, selectionApplication.VacancyId,
                null, 0, default));
            Assert.Equal(CandidateSelectionStatus.Approved, persistedSelection.Selection.Status);
            Assert.Equal("SELECTED", persistedSelection.Applicant.Application.CurrentStage().Code);
            Assert.Equal(2, (await selectionRepository.HistoryAsync(companyA, selection.Id, default)).Length);
            Assert.True(await selectionRepository.HasReceiptAsync(companyA, selectionEvent, default));
            Assert.False(await selectionRepository.HasReceiptAsync(companyB, selectionEvent, default));
            Assert.Empty(await selectionRepository.ListAsync(companyB, selectionApplication.VacancyId, null, 0, default));
            Assert.Equal(0, persistedSelection.Applicant.Vacancy.Remaining);
            selectionApplication = await db.JobApplications.SingleAsync(item => item.Id == selectionApplication.Id);
            selectionApplication.BeginOffer(now);
            var offerActor = Guid.NewGuid();
            var offer = new JobOffer(companyA, selectionApplication.Id, selectionApplication.CandidateId,
                selectionApplication.VacancyId, offerActor, now);
            var demand = persistedSelection.Applicant.ManpowerRequest;
            offer.Configure(demand.DepartmentId, demand.PositionId, demand.EmploymentTypeId,
                persistedSelection.Applicant.Vacancy.WorkLocationId, today.AddDays(15), 75000, "USD",
                "Health coverage", "Standard employment terms.", today.AddDays(30), today, now, offerActor);
            offer.SubmitForApproval(Guid.NewGuid(), false, offerActor, null, now);
            offer.MarkHeadcountReserved();
            offer.Issue(today, now, offerActor);
            db.JobOffers.Add(offer);
            db.JobOfferHistories.Add(new JobOfferHistory(Guid.NewGuid(), companyA, offer.Id, offer.Version,
                "Offer issued", offer.Status, offer.ProposedStartDate, offer.Compensation, offer.Currency,
                offer.ValidThrough, null, offerActor, now));
            await db.SaveChangesAsync();
            var offerRepository = setup.ServiceProvider.GetRequiredService<IJobOfferRepository>();
            Assert.Equal(offer.Id, Assert.Single(await offerRepository.ListAsync(companyA, null, 0, default)).Offer.Id);
            Assert.Null(await offerRepository.LoadAsync(companyB, offer.Id, false, default));
            Assert.Single(await offerRepository.DueExpiryAsync(today.AddDays(30), 100, default));
            Assert.Single(await offerRepository.HistoryAsync(companyA, offer.Id, default));
            Assert.Empty(await offerRepository.EmployeeOffersAsync(companyB, Guid.NewGuid(), default));
            var linkedEmployee = Guid.NewGuid();
            selectionApplication.AcceptOffer(now);
            offer.Respond(true, null, today, now);
            selectionApplication.CompleteHiring(now);
            offer.CompleteHiring(now, offerActor);
            var hiredCandidate = await db.Candidates.SingleAsync(item => item.Id == selectionApplication.CandidateId);
            hiredCandidate.LinkEmployment(linkedEmployee);
            var hiredVacancy = await db.Vacancies.SingleAsync(item => item.Id == selectionApplication.VacancyId);
            hiredVacancy.CompleteReservedHire();
            var sourceFile = new CandidateFile(Guid.NewGuid(), companyA, hiredCandidate.Id, Guid.NewGuid(),
                "Resume", "resume.pdf", "application/pdf", 10, "recruitment/private/resume.pdf",
                new string('c', 64), now);
            var mergedCandidate = new Candidate(companyA, Guid.NewGuid(), null, now);
            mergedCandidate.Configure(new("Avery", "Candidate", "avery-merged@example.test", null, null, null, null));
            mergedCandidate.MergeInto(hiredCandidate);
            var mergedSourceFile = new CandidateFile(Guid.NewGuid(), companyA, mergedCandidate.Id, Guid.NewGuid(),
                "Cover letter", "cover-letter.pdf", "application/pdf", 10, "recruitment/private/cover-letter.pdf",
                new string('d', 64), now);
            db.CandidateFiles.AddRange(sourceFile, mergedSourceFile);
            db.Candidates.Add(mergedCandidate);
            db.JobOfferHistories.Add(new JobOfferHistory(Guid.NewGuid(), companyA, offer.Id, offer.Version,
                "Hiring completed", offer.Status, offer.ProposedStartDate, offer.Compensation, offer.Currency,
                offer.ValidThrough, null, offerActor, now));
            await db.SaveChangesAsync();
            var hiringSource = setup.ServiceProvider.GetRequiredService<ICompletedHireReader>();
            Assert.Equal(new CompletedHire(offer.Id, linkedEmployee, offer.Number),
                Assert.Single(await hiringSource.ListAsync(companyA, default)));
            Assert.Empty(await hiringSource.ListAsync(companyB, default));
            Assert.Equal(JobOfferStatus.Accepted, offer.Status);
            Assert.Equal(ApplicationOutcome.Hired, selectionApplication.Outcome);
            Assert.Equal(linkedEmployee, hiredCandidate.EmployeeId);
            Assert.Equal(1, await db.CandidateFiles.CountAsync(item => item.Id == sourceFile.Id));
            Assert.True(await db.JobOffers.AnyAsync(item => item.Id == offer.Id && item.Status == JobOfferStatus.Accepted));
            Assert.True(await db.JobApplications.AnyAsync(item => item.Id == selectionApplication.Id && item.Outcome == ApplicationOutcome.Hired));
            Assert.True(await db.Candidates.AnyAsync(item => item.Id == hiredCandidate.Id && item.EmployeeId == linkedEmployee));
            var sourceFiles = await offerRepository.HiredCandidateFilesAsync(companyA, linkedEmployee, null, default);
            Assert.Equal(2, sourceFiles.Length);
            Assert.Contains(sourceFiles, item => item.Id == sourceFile.Id);
            Assert.Contains(sourceFiles, item => item.Id == mergedSourceFile.Id);
            Assert.Empty(await offerRepository.HiredCandidateFilesAsync(companyB, linkedEmployee, null, default));
            Assert.Empty(await offerRepository.HiredCandidateFilesAsync(companyA, Guid.NewGuid(), null, default));
            assessment = await db.CandidateAssessments.SingleAsync(item => item.Id == assessment.Id);
            verification = await db.CandidateVerifications.SingleAsync(item => item.Id == verification.Id);
            selectionApplication = await db.JobApplications.SingleAsync(item => item.Id == selectionApplication.Id);
            var evaluator = Guid.NewGuid();
            assessment.RecordResult(evaluator, Guid.NewGuid(), 80, "Satisfactory test result.", now.AddHours(1));
            var verifier = Guid.NewGuid();
            verification.Update(CandidateVerificationStatus.Pending, true, "Consent record 17", null, now, verifier);
            verification.Update(CandidateVerificationStatus.InProgress, true, null, null, now.AddHours(1), verifier);
            verification.Update(CandidateVerificationStatus.Verified, true, null, "Employment confirmed.", now.AddDays(1), verifier);
            await db.SaveChangesAsync();
            Assert.Equal(assessment.Id, (await assessmentRepository.AssessmentDetailAsync(companyA, assessment.Id, default))?.Assessment.Id);
            Assert.Equal(CandidateAssessmentStatus.Passed,
                (await assessmentRepository.AssessmentDetailAsync(companyA, assessment.Id, default))?.Assessment.Status);
            Assert.Single(await assessmentRepository.AssessmentsAsync(companyA, new(0, null), default));
            Assert.Single(await assessmentRepository.AssessmentAttachmentsAsync(companyA, [assessment.Id], default));
            Assert.Equal(verification.Id, (await assessmentRepository.VerificationDetailAsync(companyA, verification.Id, default))?.Verification.Id);
            Assert.Equal(CandidateVerificationStatus.Verified,
                (await assessmentRepository.VerificationDetailAsync(companyA, verification.Id, default))?.Verification.Status);
            Assert.Single(await assessmentRepository.VerificationsAsync(companyA, new(0, null), default));
            Assert.Single(await assessmentRepository.VerificationAttachmentsAsync(companyA, [verification.Id], default));
            Assert.Empty(await assessmentRepository.AssessmentsAsync(companyB, new(0, null), default));
            Assert.Null(await assessmentRepository.AssessmentDetailAsync(companyB, assessment.Id, default));
            Assert.Empty(await assessmentRepository.VerificationsAsync(companyB, new(0, null), default));
            Assert.Null(await assessmentRepository.VerificationDetailAsync(companyB, verification.Id, default));

            await using var work = provider.CreateAsyncScope();
            var settings = work.ServiceProvider.GetRequiredService<RecruitmentSettingsService>();
            var original = Assert.Single(await settings.ListPipelinesAsync(default));
            var reversed = original.StageIds.Reverse().ToArray();
            Assert.True(original.RequiresFinalSelectionApproval);
            var input = new PipelineInput(original.Code, original.Name, null, true, reversed, original.RowVersion);
            var changed = await settings.SavePipelineAsync(original.Id, input, default);
            Assert.Equal(reversed, Assert.Single(await settings.ListPipelinesAsync(default)).StageIds);
            Assert.False(changed.RequiresFinalSelectionApproval);
            Assert.True(selectionApplication.SelectionApprovalRequired);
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

    private static JobApplication CreateApplication(RecruitmentDbContext db, Guid company,
        RecruitmentPipeline pipeline, RecruitmentReference[] references, string stageCode, DateOnly today, DateTime now,
        bool includeSelected = false)
    {
        var stage = references.Single(item => item.Kind == ReferenceKind.Stage && item.Code == stageCode);
        var request = new ManpowerRequest(company, Guid.NewGuid(), now);
        request.SetDetails(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            references.Single(item => item.Kind == ReferenceKind.RequestReason && item.Code == "ADDITIONAL").Id,
            references.Single(item => item.Kind == ReferenceKind.Priority && item.Code == "NORMAL").Id,
            null, "Integration test demand", 1, today));
        request.Submit(now);
        var approvalId = Guid.NewGuid();
        request.AttachApproval(approvalId, 1);
        request.Finish(ManpowerStatus.Approved, approvalId);
        db.ManpowerRequests.Add(request);
        var vacancy = new Vacancy(request, Guid.NewGuid(), now);
        vacancy.Configure(new("Integration test vacancy", "Description", "Responsibilities", "Qualifications", null, null, null,
            WorkArrangement.Remote, null, Guid.NewGuid(), Guid.NewGuid(), today, today.AddDays(5), pipeline.Id, 1, false));
        vacancy.ChangeStatus(VacancyStatus.Open, today);
        db.Vacancies.Add(vacancy);
        var candidate = new Candidate(company, Guid.NewGuid(), null, now);
        candidate.Configure(new("Test", Guid.NewGuid().ToString("N")[..8], $"{Guid.NewGuid():N}@example.test",
            null, null, null, null));
        candidate.SetConsent(true, false);
        db.Candidates.Add(candidate);
        var stages = new List<ApplicationStage> { new(stage.Id, stage.Code, stage.Name, 1) };
        if (includeSelected)
        {
            var selected = references.Single(item => item.Kind == ReferenceKind.Stage && item.Code == "SELECTED");
            stages.Add(new(selected.Id, selected.Code, selected.Name, 2));
            var jobOffer = references.Single(item => item.Kind == ReferenceKind.Stage && item.Code == "JOB_OFFER");
            stages.Add(new(jobOffer.Id, jobOffer.Code, jobOffer.Name, 3));
            var preEmployment = references.Single(item => item.Kind == ReferenceKind.Stage && item.Code == "PRE_EMPLOYMENT");
            stages.Add(new(preEmployment.Id, preEmployment.Code, preEmployment.Name, 4));
            var hired = references.Single(item => item.Kind == ReferenceKind.Stage && item.Code == "HIRED");
            stages.Add(new(hired.Id, hired.Code, hired.Name, 5));
        }
        var application = new JobApplication(candidate, vacancy, pipeline, stages.ToArray(), Guid.NewGuid(), today, now);
        db.JobApplications.Add(application);
        return application;
    }
}
