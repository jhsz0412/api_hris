using Approvals.Application;
using Approvals.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Performance.Application;
using Performance.Domain;
using Performance.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class PerformancePeriodTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task AssignmentsKeepSnapshotsAndRejectSelfReviewAndCrossCompanyAccess()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_PerformancePeriodTest_{Guid.NewGuid():N}";
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var access = new Access(company);
        var directory = new Directory();
        var approvals = new ApprovalsStub();
        var sources = new Sources();
        await using var provider = new ServiceCollection().AddPerformance(settings).AddSingleton<IPerformanceAccess>(access)
            .AddSingleton<IPerformanceDirectory>(directory).AddSingleton<IPerformanceEvidence, Evidence>()
            .AddSingleton<IApprovalConsumerService>(approvals)
            .AddSingleton<IPerformanceRelatedSources>(sources)
            .AddSingleton(TimeProvider.System).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PerformanceDbContext>();
        var templates = scope.ServiceProvider.GetRequiredService<EvaluationTemplateService>();
        var periods = scope.ServiceProvider.GetRequiredService<PerformancePeriodService>();
        var goals = scope.ServiceProvider.GetRequiredService<PerformanceGoalService>();
        var selfAssessments = scope.ServiceProvider.GetRequiredService<SelfAssessmentService>();
        var supervisor = scope.ServiceProvider.GetRequiredService<SupervisorReviewService>();
        var finals = scope.ServiceProvider.GetRequiredService<FinalEvaluationService>();
        var plans = scope.ServiceProvider.GetRequiredService<ImprovementPlanService>();
        var historical = scope.ServiceProvider.GetRequiredService<PerformanceHistoryService>();
        var related = scope.ServiceProvider.GetRequiredService<PerformanceSourceService>();
        var reviewer = Employment("Supervisor");
        var alternate = Employment("Alternate reviewer");
        var employee = Employment("Employee", reviewer.Snapshot.EmployeeId);
        var samePerson = Employment("Second employment", reviewer.Snapshot.EmployeeId) with { PersonId = employee.PersonId };
        var selfReview = employee with { SupervisorId = samePerson.Snapshot.EmployeeId };
        directory.Rows = [reviewer, alternate, selfReview, samePerson];

        try
        {
            await db.Database.MigrateAsync();
            await new PerformanceSeeder(db).SeedAsync([company, other]);
            var seed = Assert.Single(await templates.ListAsync(default), template => template.Code == "ANNUAL-STARTER");
            var starter = await templates.SaveAsync(seed.Id, new(seed.Code, seed.Definition with { RequiresCentralApproval = true }, seed.RowVersion), default);
            var published = await templates.PublishAsync(starter.Id, new(starter.RowVersion), default);
            var option = Assert.Single((await periods.OptionsAsync(default)).Templates);
            var today = Directory.Today;
            var deadlines = new EvaluationDeadlines(today.AddDays(5), today.AddMonths(1), today.AddMonths(1).AddDays(3), today.AddMonths(1).AddDays(7));
            var input = new PerformancePeriodInput("Cycle", today, today.AddMonths(1), deadlines, option.RevisionId, null, null, null, null);
            await Assert.ThrowsAsync<ArgumentException>(() => periods.SaveAsync(null,
                input with { Deadlines = deadlines with { SelfAssessment = today } }, default));
            db.ChangeTracker.Clear();
            var periodId = await periods.SaveAsync(null, input, default);
            var draft = Assert.Single(await periods.ListAsync(default));
            await periods.CommandAsync(periodId, new("open", draft.RowVersion, null, null), default);
            var opened = Assert.Single(await periods.ListAsync(default));
            var assignment = new PerformanceAssignmentInput([employee.Snapshot.EmployeeId], opened.RowVersion, null, null);
            await Assert.ThrowsAsync<ArgumentException>(() => periods.AssignAsync(periodId, assignment, default));
            db.ChangeTracker.Clear();

            directory.Rows = [reviewer, alternate, employee, samePerson];
            var id = Assert.Single(await periods.AssignAsync(periodId, assignment, default));
            Assert.Equal(id, Assert.Single(await periods.AssignAsync(periodId, assignment, default)));
            var row = Assert.Single(await periods.EvaluationsAsync(periodId, null, default));
            Assert.Equal(reviewer.Snapshot.EmployeeId, row.ReviewerEmployeeId);
            Assert.Equal(employee.Snapshot, row.Employment);
            await Assert.ThrowsAsync<ArgumentException>(() => periods.EvaluationCommandAsync(id,
                new("reassign", row.RowVersion, "Reviewer conflict", samePerson.Snapshot.EmployeeId), default));
            await periods.EvaluationCommandAsync(id, new("reassign", row.RowVersion, "Supervisor unavailable", alternate.Snapshot.EmployeeId), default);
            await templates.SaveAsync(starter.Id, new(starter.Code, starter.Definition with { Name = "New draft" }, published.RowVersion), default);
            var detail = await periods.EvaluationAsync(id, default);
            Assert.Equal(starter.Definition.Name, detail.Template.Definition.Name);
            Assert.Equal(alternate.Snapshot.EmployeeId, detail.Evaluation.ReviewerEmployeeId);
            Assert.Contains(detail.History, x => x.PreviousReviewerId == reviewer.Snapshot.EmployeeId &&
                x.NewReviewerId == alternate.Snapshot.EmployeeId && x.Reason == "Supervisor unavailable");

            var progress = Assert.Single(await periods.ListAsync(default));
            await periods.CommandAsync(periodId, new("extend", progress.RowVersion, "Approved extension",
                deadlines with { FinalReview = deadlines.FinalReview.AddDays(5) }), default);
            Assert.Equal(deadlines.FinalReview.AddDays(5), (await periods.EvaluationAsync(id, default)).Deadlines.FinalReview);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            var target = new GoalTarget("Improve turnaround", null, GoalMeasurementType.Numeric, "days",
                10, 5, GoalDirection.LowerIsBetter, today.AddDays(20), "Deliver agreed work within five days.");
            var goalId = await goals.SaveAsync(id, null, new(0, 0, target, null), true, default);
            var draftGoal = Assert.Single((await goals.ListAsync(id, true, default)).Goals);
            Assert.Equal(60m, draftGoal.Weight);
            await Assert.ThrowsAsync<InvalidOperationException>(() => goals.CommandAsync(id, goalId,
                Command("agree", draftGoal.RowVersion), true, default));
            db.ChangeTracker.Clear();
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            await goals.CommandAsync(id, goalId, Command("agree", draftGoal.RowVersion), false, default);
            var agreed = Assert.Single((await goals.ListAsync(id, false, default)).Goals);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            await goals.CommandAsync(id, goalId, Command("progress", agreed.RowVersion) with { Actual = 7 }, true, default);
            var reported = Assert.Single((await goals.ListAsync(id, true, default)).Goals);
            Assert.Equal(60m, reported.Attainment);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => goals.CommandAsync(id, goalId,
                Command("resolve", reported.RowVersion), false, default));
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            await goals.CommandAsync(id, goalId, Command("resolve", reported.RowVersion) with { Remarks = "Verified against delivery log." },
                false, default);
            Assert.Equal(PerformanceGoalStatus.NotAchieved, Assert.Single((await goals.ListAsync(id, false, default)).Goals).Status);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            var content = new SelfAssessmentContent("Delivered the assigned work.", null, "Accuracy", null,
                [new(0, 0, 3, "Baseline improved."), new(1, 0, 4, "Reviewed work with peers.")], []);
            await selfAssessments.SaveAsync(id, new(content, null, false), default);
            var selfDraft = await selfAssessments.OwnAsync(id, default);
            Assert.Equal(SelfAssessmentStatus.Draft, selfDraft.Status);
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            Assert.Empty((await selfAssessments.ReviewerAsync(id, default)).History);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => selfAssessments.OwnAsync(id, default));
            access.EmployeeId = employee.Snapshot.EmployeeId;
            await Assert.ThrowsAsync<ArgumentException>(() => selfAssessments.SaveAsync(id,
                new(content with { Ratings = [new(0, 0, 8, "Out of scale")] }, selfDraft.RowVersion, true), default));
            var submitted = await selfAssessments.SaveAsync(id, new(content, selfDraft.RowVersion, true), default);
            Assert.Equal(submitted, await selfAssessments.SaveAsync(id, new(content, selfDraft.RowVersion, true), default));
            var ownSubmitted = await selfAssessments.OwnAsync(id, default);
            Assert.False(ownSubmitted.Editable);
            Assert.Single(Assert.Single(ownSubmitted.History).GoalProgress);
            await Assert.ThrowsAsync<InvalidOperationException>(() => selfAssessments.SaveAsync(id,
                new(content with { Accomplishments = "Changed after submission." }, ownSubmitted.RowVersion, false), default));
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            var reviewerView = await selfAssessments.ReviewerAsync(id, default);
            Assert.True(reviewerView.CanReturn);
            await selfAssessments.ReturnAsync(id, new(reviewerView.RowVersion!, "Clarify the delivery details."), default);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            var returned = await selfAssessments.OwnAsync(id, default);
            Assert.True(returned.Editable);
            await selfAssessments.SaveAsync(id, new(content with { Accomplishments = "Delivered twice." }, returned.RowVersion, true), default);
            var resubmitted = await selfAssessments.OwnAsync(id, default);
            Assert.Equal(new[] { 2, 1 }, resubmitted.History.Select(x => x.Number));
            Assert.Equal(content.Accomplishments, resubmitted.History[1].Content.Accomplishments);
            var supervisorContent = new SupervisorReviewContent([new(0, 0, 3, false, null, "Verified delivery."),
                new(1, 0, 5, false, null, "Delivered accurate work.")], "Consistent delivery.", "Consider a promotion.",
                PersonnelRecommendationType.Promotion);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => supervisor.SaveAsync(id, new(supervisorContent, null, true), default));
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            Assert.Equal(3.8m, (await supervisor.PreviewAsync(id, supervisorContent, default)).Rating);
            await supervisor.SaveAsync(id, new(supervisorContent, null, false), default);
            var review = await supervisor.GetAsync(id, default);
            Assert.Equal(3.4m, review.SelfScore?.Rating);
            access.EmployeeId = null;
            Assert.Null((await supervisor.GetAsync(id, default)).Draft);
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            await supervisor.SaveAsync(id, new(supervisorContent, review.RowVersion, true), default);
            access.EmployeeId = null;
            var submission = await supervisor.GetAsync(id, default);
            Assert.Equal(3.8m, Assert.Single(submission.History).Score.Rating);
            await supervisor.ReturnAsync(id, new(submission.RowVersion!, "Clarify the KPI verification."), default);
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            var correction = await supervisor.GetAsync(id, default);
            await supervisor.SaveAsync(id, new(supervisorContent with { Feedback = "Verified corrections." }, correction.RowVersion, true), default);
            var reviewHistory = await supervisor.GetAsync(id, default);
            Assert.Equal(SupervisorReviewStatus.Resubmitted, reviewHistory.Status);
            Assert.Equal("Consistent delivery.", reviewHistory.History[1].Content.Feedback);
            access.EmployeeId = null;
            sources.CaseId = Guid.NewGuid();
            var links = await related.ReadAsync(id, default);
            await related.CommandAsync(id, new("case", sources.CaseId, "Related authorized source", links.RowVersion), default);
            Assert.Equal(sources.CaseId, (await related.ReadAsync(id, default)).CaseId);
            sources.Visible = false;
            Assert.Null((await related.ReadAsync(id, default)).CaseId);
            Assert.DoesNotContain((await periods.EvaluationAsync(id, default)).History, x => x.Action == "Restricted case reference changed");
            var ready = await finals.ReadAsync(id, default);
            Assert.True(ready.RequiresApproval);
            var first = await finals.StartAsync(id, new(ready.EvaluationVersion, 4.25m, "Documented verification",
                "Final performance feedback.", null), default);
            var rejected = await finals.ReadAsync(id, default);
            var failedVersion = Assert.Single(rejected.Versions);
            Assert.Equal(PerformanceResultStatus.Returned, failedVersion.Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => finals.CommandAsync(id, first,
                new("release", failedVersion.RowVersion, null), default));
            approvals.Ready = true;
            var submittedResult = await finals.StartAsync(id, new(rejected.EvaluationVersion, 4.25m, "Documented verification",
                "Final performance feedback.", null), default);
            var pendingFinal = await finals.ReadAsync(id, default);
            Assert.Equal(PerformanceResultStatus.UnderApproval, pendingFinal.Versions[0].Status);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            Assert.Empty(await finals.ReleasedAsync(id, default));
            access.EmployeeId = null;
            var cycle = Assert.IsType<ApprovalSubmission>(approvals.Submission);
            var receipt = pendingFinal.Versions[0].ApprovalId!.Value;
            var handler = scope.ServiceProvider.GetServices<IApprovalOutcomeHandler>().Single(x => x.ApplicationTypeCode == ApprovalApplicationType.PerformanceEvaluation);
            var outcome = new ApprovalOutcomeV1(Guid.NewGuid(), company, ApprovalApplicationType.PerformanceEvaluation, submittedResult,
                employee.Snapshot.EmployeeId, receipt, cycle.SubmissionKey, ApprovalOutcome.Approved, DateTime.UtcNow);
            await handler.ApplyAsync(outcome, default);
            await handler.ApplyAsync(outcome, default);
            var authorized = (await finals.ReadAsync(id, default)).Versions[0];
            Assert.Equal(PerformanceResultStatus.Finalized, authorized.Status);
            await finals.CommandAsync(id, submittedResult, new("release", authorized.RowVersion, null), default);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            var released = Assert.Single(await finals.ReleasedAsync(id, default));
            await finals.AcknowledgeAsync(id, released.Id, new(released.RowVersion, true, "Requesting a follow-up"), default);
            var acknowledged = Assert.Single(await finals.ReleasedAsync(id, default));
            Assert.Equal(4.25m, acknowledged.Rating);
            Assert.True(acknowledged.Disagreed);
            access.EmployeeId = null;
            await finals.CommandAsync(id, submittedResult, new("complete", acknowledged.RowVersion, null), default);
            var completed = await finals.ReadAsync(id, default);
            Assert.True(completed.CanAmend);
            await finals.StartAsync(id, new(completed.EvaluationVersion, 4m, "Revised documentation", "Amended feedback",
                "Approved correction"), default);
            var amended = await finals.ReadAsync(id, default);
            Assert.Equal(3, amended.Versions.Length);
            Assert.Equal(PerformanceResultStatus.UnderApproval, amended.Versions[0].Status);
            Assert.Equal(4.25m, amended.Versions[1].Rating);
            Assert.Empty(await plans.ListAsync(false, employee.Snapshot.EmployeeId, default));
            var planInput = new ImprovementPlanInput(Guid.NewGuid(), employee.Snapshot.EmployeeId, alternate.Snapshot.EmployeeId,
                submittedResult, new("Improve handoffs", today, today.AddDays(30), [today.AddDays(15)],
                    [new("Handoff", "Inconsistent updates", "Document each handoff", "Weekly record of completed handoffs", "Weekly coaching")],
                    "Discuss a documentation workshop."), null);
            var planId = await plans.SaveAsync(null, planInput, default);
            Assert.Equal(planId, await plans.SaveAsync(null, planInput, default));
            var planDraft = await plans.DetailAsync(planId, false, default);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            Assert.Empty(await plans.ListAsync(true, null, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => plans.DetailAsync(planId, true, default));
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            access.CompanyWide = false;
            await plans.CommandAsync(planId, PlanCommand("activate", planDraft.RowVersion), default);
            access.EmployeeId = employee.Snapshot.EmployeeId;
            var ownPlan = await plans.DetailAsync(planId, true, default);
            Assert.True(ownPlan.CanAcknowledge);
            Assert.Null(ownPlan.LinkedResultId);
            await plans.AcknowledgeAsync(planId, new(ownPlan.RowVersion, "Received"), default);
            access.EmployeeId = alternate.Snapshot.EmployeeId;
            var acknowledgedPlan = await plans.DetailAsync(planId, false, default);
            await plans.CommandAsync(planId, PlanCommand("extend", acknowledgedPlan.RowVersion) with
            {
                Remarks = "Additional coaching time", Target = today.AddDays(40), ReviewDates = [today.AddDays(35)]
            }, default);
            var extendedPlan = await plans.DetailAsync(planId, false, default);
            Assert.Equal(ImprovementPlanStatus.Extended, extendedPlan.Plan.Status);
            await plans.CommandAsync(planId, PlanCommand("review", extendedPlan.RowVersion) with
            {
                Remarks = "Final progress review", Objectives = [new(0, "Weekly handoffs documented", true)]
            }, default);
            var reviewedPlan = await plans.DetailAsync(planId, false, default);
            await plans.CommandAsync(planId, PlanCommand("complete", reviewedPlan.RowVersion) with
            {
                Remarks = "Objectives satisfied", Outcome = ImprovementOutcome.Met
            }, default);
            Assert.Equal(ImprovementOutcome.Met, (await plans.DetailAsync(planId, false, default)).Outcome);
            access.EmployeeId = null;
            access.CompanyWide = true;
            var employeeHistory = await historical.EmployeeAsync(employee.Snapshot.EmployeeId, default);
            Assert.Equal(4.25m, Assert.Single(employeeHistory.Results).Rating);
            Assert.Equal(PersonnelRecommendationType.Promotion, employeeHistory.Results[0].PersonnelRecommendation);
            Assert.Single(employeeHistory.Plans);
            var overview = await historical.OverviewAsync(periodId, null, default);
            Assert.Equal(1, overview.PendingApproval);
            Assert.Empty(overview.Ratings);
            access.EmployeeId = reviewer.Snapshot.EmployeeId;
            access.CompanyWide = false;
            await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.ListAsync(id, false, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => goals.ListAsync(id, true, default));
            access.CompanyWide = true;
            access.Company = other;
            Assert.Empty(await periods.ListAsync(default));
            Assert.Empty(await periods.EvaluationsAsync(null, null, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => periods.EvaluationAsync(id, default));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static PerformanceEmployment Employment(string name, Guid? supervisor = null) =>
        new(new(Guid.NewGuid(), name, name, Guid.NewGuid(), "Department", Guid.NewGuid(), "Position", Guid.NewGuid(),
            "Employment type"), Guid.NewGuid(), supervisor, Directory.Today.AddYears(-1), null, true);

    private static PerformanceGoalCommand Command(string action, byte[] version) =>
        new(action, version, null, null, null, null, null, null, null);

    private static ImprovementPlanCommand PlanCommand(string action, byte[] version) =>
        new(action, version, null, null, null, null, null);

    private sealed class Access(Guid company) : IPerformanceAccess
    {
        public Guid Company { get; set; } = company;
        public Guid? EmployeeId { get; set; }
        public bool CompanyWide { get; set; } = true;
        public PerformanceActor Require(string permission, bool write) => new(Company, Guid.NewGuid(), EmployeeId, CompanyWide);
    }

    private sealed class Directory : IPerformanceDirectory
    {
        public static readonly DateOnly Today = new(2027, 1, 1);
        public PerformanceEmployment[] Rows { get; set; } = [];
        public Task<PerformanceApplicability> ApplicabilityAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new PerformanceApplicability([], [], [], []));
        public Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Today);
        public Task<PerformanceEmployment[]> EmploymentsAsync(Guid companyId, DateOnly today, CancellationToken ct) =>
            Task.FromResult(Rows);
    }

    private sealed class Evidence : IPerformanceEvidence
    {
        public Task<PerformanceEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct) =>
            Task.FromResult(Array.Empty<PerformanceEvidence>());
    }

    private sealed class ApprovalsStub : IApprovalConsumerService
    {
        public bool Ready { get; set; }
        public ApprovalSubmission? Submission { get; private set; }
        public Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct) =>
            Task.FromResult<ApprovalConsumerStatus?>(null);

        public Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
        {
            if (!Ready) throw new ApprovalSubmissionRejectedException("No applicable approval workflow.");
            Submission = submission;
            return Task.FromResult(new ApprovalSubmissionResult(new(Guid.NewGuid(), Guid.NewGuid(), 1, ApprovalRequestStatus.Pending), false));
        }

        public Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Sources : IPerformanceRelatedSources
    {
        public Guid CaseId { get; set; }
        public bool Visible { get; set; } = true;
        public Task<Dictionary<Guid, string>> OnboardingAsync(Guid company, CancellationToken ct) =>
            Task.FromResult(new Dictionary<Guid, string>());
        public Task<PerformanceChoice[]> CasesAsync(Guid company, Guid employee, CancellationToken ct) =>
            Task.FromResult<PerformanceChoice[]>(Visible ? [new(CaseId, "CASE-1")] : []);
        public Task<PerformanceSeparationReference?> SeparationAsync(Guid company, Guid employee, CancellationToken ct) =>
            Task.FromResult<PerformanceSeparationReference?>(null);
    }
}
