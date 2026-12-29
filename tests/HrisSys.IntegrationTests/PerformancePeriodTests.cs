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
            .AddSingleton<IPerformanceDirectory>(directory).AddSingleton(TimeProvider.System).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PerformanceDbContext>();
        var templates = scope.ServiceProvider.GetRequiredService<EvaluationTemplateService>();
        var periods = scope.ServiceProvider.GetRequiredService<PerformancePeriodService>();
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

    private sealed class Access(Guid company) : IPerformanceAccess
    {
        public Guid Company { get; set; } = company;
        public PerformanceActor Require(string permission, bool write) => new(Company, Guid.NewGuid(), null);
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
}
