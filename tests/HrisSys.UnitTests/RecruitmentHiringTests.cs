using Recruitment.Domain;

namespace HrisSys.UnitTests;

public sealed class RecruitmentHiringTests
{
    [Fact]
    public void CandidateEmploymentLinkIsExplicitAndImmutable()
    {
        var company = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var candidate = new Candidate(company, Guid.NewGuid(), null, DateTime.UtcNow);
        candidate.Configure(new("Avery", "Candidate", "avery@example.test", null, null, null, null));

        candidate.LinkEmployment(employee);
        candidate.LinkEmployment(employee);

        Assert.Equal(employee, candidate.EmployeeId);
        Assert.Null(candidate.Email);
        Assert.Null(candidate.FirstName);
        Assert.Throws<InvalidOperationException>(() => candidate.LinkEmployment(Guid.NewGuid()));
    }

    [Fact]
    public void HiringCompletionRequiresAnAcceptedReservedOfferAndIsOneTime()
    {
        var now = new DateTime(2026, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        var today = DateOnly.FromDateTime(now);
        var actor = Guid.NewGuid();
        var offer = new JobOffer(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), actor, now);
        offer.Configure(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, today, 0, "USD", null,
            "Employment terms", today.AddDays(5), today, now, actor);
        offer.SubmitForApproval(Guid.NewGuid(), false, actor, null, now);
        offer.Issue(today, now, actor);
        offer.Respond(true, null, today, now);
        offer.MarkHeadcountReserved();

        offer.CompleteHiring(now, actor);

        Assert.False(offer.HeadcountReserved);
        Assert.Throws<InvalidOperationException>(() => offer.CompleteHiring(now, actor));
    }

    [Fact]
    public void ApplicationCanOnlyCompleteHiringFromPreEmploymentIntoHired()
    {
        var (candidate, vacancy, pipeline, stages, now) = ApplicationFixture();
        var application = new JobApplication(candidate, vacancy, pipeline, stages, Guid.NewGuid(),
            DateOnly.FromDateTime(now), now);
        application.Select(now);
        application.BeginOffer(now);
        application.AcceptOffer(now);

        application.CompleteHiring(now);

        Assert.Equal("HIRED", application.CurrentStage().Code);
        Assert.Equal(ApplicationOutcome.Hired, application.Outcome);
        Assert.False(application.IsActive);
        Assert.Throws<InvalidOperationException>(() => application.CompleteHiring(now));
    }

    [Fact]
    public void CompletingHireTransfersReservedHeadcountAndFillsVacancyAtCapacity()
    {
        var (_, vacancy, _, _, _) = ApplicationFixture();
        vacancy.ReserveHeadcount();

        vacancy.CompleteReservedHire();

        Assert.Equal(0, vacancy.ReservedHeadcount);
        Assert.Equal(1, vacancy.HiredHeadcount);
        Assert.Equal(VacancyStatus.Filled, vacancy.Status);
        Assert.Throws<InvalidOperationException>(() => vacancy.CompleteReservedHire());
    }

    private static (Candidate Candidate, Vacancy Vacancy, RecruitmentPipeline Pipeline, ApplicationStage[] Stages, DateTime Now)
        ApplicationFixture()
    {
        var company = Guid.NewGuid();
        var now = new DateTime(2026, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        var today = DateOnly.FromDateTime(now);
        var request = new ManpowerRequest(company, Guid.NewGuid(), now);
        request.SetDetails(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            null, "Approved hiring plan", 1, today));
        request.Submit(now);
        var approvalId = Guid.NewGuid();
        request.AttachApproval(approvalId, 1);
        request.Finish(ManpowerStatus.Approved, approvalId);

        var stageRows = new[]
        {
            ("APPLIED", "Applied"),
            ("SELECTED", "Selected"),
            ("JOB_OFFER", "Job Offer"),
            ("PRE_EMPLOYMENT", "Pre-employment"),
            ("HIRED", "Hired")
        }.Select((item, index) =>
        {
            var stage = new RecruitmentReference(company, item.Item1, ReferenceKind.Stage);
            stage.Configure(item.Item2, null, true, index + 1);
            return (Reference: stage, Code: item.Item1, Name: item.Item2);
        }).ToArray();
        var pipeline = new RecruitmentPipeline(company, RecruitmentPipeline.DefaultCode);
        pipeline.Configure("Standard", null, true, stageRows.Select(item => item.Reference).ToArray());
        var vacancy = new Vacancy(request, Guid.NewGuid(), now);
        vacancy.Configure(new("Software Engineer", "Description", "Responsibilities", "Qualifications", null, null, null,
            WorkArrangement.Remote, null, Guid.NewGuid(), Guid.NewGuid(), today, today, pipeline.Id, 1, false));
        vacancy.ChangeStatus(VacancyStatus.Open, today);
        var candidate = new Candidate(company, Guid.NewGuid(), null, now);
        candidate.Configure(new("Avery", "Candidate", "avery@example.test", null, null, null, null));
        candidate.SetConsent(true, false);
        var stages = stageRows.Select((item, index) => new ApplicationStage(item.Reference.Id, item.Code, item.Name, index + 1))
            .ToArray();
        return (candidate, vacancy, pipeline, stages, now);
    }
}
