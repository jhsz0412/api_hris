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
        await using var provider = new ServiceCollection().AddPerformance(settings).AddSingleton<IPerformanceAccess>(access)
            .AddSingleton<IPerformanceDirectory>(directory).AddSingleton<IPerformanceEvidence, Evidence>()
            .AddSingleton(TimeProvider.System).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PerformanceDbContext>();
        var templates = scope.ServiceProvider.GetRequiredService<EvaluationTemplateService>();
        var periods = scope.ServiceProvider.GetRequiredService<PerformancePeriodService>();
        var goals = scope.ServiceProvider.GetRequiredService<PerformanceGoalService>();
        var selfAssessments = scope.ServiceProvider.GetRequiredService<SelfAssessmentService>();
        var supervisor = scope.ServiceProvider.GetRequiredService<SupervisorReviewService>();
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
            var starter = Assert.Single(await templates.ListAsync(default));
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
                new(1, 0, 5, false, null, "Delivered accurate work.")], "Consistent delivery.", "Consider a mentoring assignment.");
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
}
