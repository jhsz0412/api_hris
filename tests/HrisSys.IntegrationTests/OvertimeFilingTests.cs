using Microsoft.EntityFrameworkCore;
using Overtime.Application;
using Overtime.Domain;
using Overtime.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class OvertimeFilingTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ConcurrentOvernightFilingAllowsOnlyOneRequestAndReplaysTheWinningSubmission()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OvertimeFiling_"
            + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<OvertimeDbContext>();
        OvertimeDbContext.Configure(options, connection);
        await using var left = new OvertimeDbContext(options.Options);
        await using var right = new OvertimeDbContext(options.Options);
        try
        {
            await left.Database.MigrateAsync();
            var company = Guid.NewGuid();
            var employee = Guid.NewGuid();
            var user = Guid.NewGuid();
            var actor = new OvertimeActor(company, user, employee);
            var access = new FilingAccess(actor);
            var directory = new FilingDirectory(employee);
            var leftStore = new OvertimeStore(left);
            var rightStore = new OvertimeStore(right);
            var workDate = new DateOnly(2027, 3, 31);
            await leftStore.WriteAsync(company, () =>
            {
                leftStore.Add(OvertimePolicyRevision.Publish(company, Guid.NewGuid(), "Night operations", workDate,
                    new OvertimeRules { AllowAfterShift = true, Rounding = OvertimeRounding.Down, RoundingIncrementMinutes = 5 }));
                return Task.FromResult(true);
            }, default);
            var first = new OvertimeRequestService(access, directory, leftStore,
                new OvertimeFilingValidator(leftStore, directory, TimeProvider.System), TimeProvider.System);
            var second = new OvertimeRequestService(access, directory, rightStore,
                new OvertimeFilingValidator(rightStore, directory, TimeProvider.System), TimeProvider.System);
            var draft = new OvertimeDraft(employee, workDate, workDate.ToDateTime(new(23, 30)),
                workDate.AddDays(1).ToDateTime(new(1, 30)), 13, false, "Month-end work", null, []);
            var firstId = Guid.NewGuid();
            var secondId = Guid.NewGuid();
            var saved = await first.SaveAsync(firstId, new(Guid.NewGuid(), 0, draft), default);
            Assert.Equal(105, saved.Plan.RequestedMinutes);
            Assert.Equal(new[] { 26, 79 }, saved.Plan.Segments.Select(x => x.Minutes));
            Assert.Equal(new[] { workDate, workDate.AddDays(1) }, saved.Plan.Segments.Select(x => x.Date));
            await second.SaveAsync(secondId, new(Guid.NewGuid(), 0, draft), default);

            var firstAction = new OvertimeAction(Guid.NewGuid(), 1);
            var secondAction = new OvertimeAction(Guid.NewGuid(), 1);
            var results = await Task.WhenAll(Submit(first, firstId, firstAction), Submit(second, secondId, secondAction));
            var winner = Assert.Single(results, x => x is not null)!;
            var winnerService = winner.Id == firstId ? first : second;
            var winnerAction = winner.Id == firstId ? firstAction : secondAction;
            var replay = await winnerService.SubmitAsync(winner.Id, winnerAction, default);
            Assert.Equal(OvertimeRequestState.Submitted, replay.State);
            Assert.Equal(2, replay.History.Length);

            var workOverlap = draft with { Start = workDate.ToDateTime(new(21, 30)) };
            Assert.Contains((await first.PreviewAsync(null, workOverlap, default)).Issues, x => x.Message.Contains("regular shift"));
            directory.OnLeave = true;
            Assert.Contains((await first.PreviewAsync(null, draft, default)).Issues, x => x.Message.Contains("approved leave"));
            access.Actor = actor with { CompanyId = Guid.NewGuid() };
            await Assert.ThrowsAsync<KeyNotFoundException>(() => first.GetAsync(winner.Id, default));
        }
        finally { await left.Database.EnsureDeletedAsync(); }
    }

    private static async Task<OvertimeRequestView?> Submit(OvertimeRequestService service, Guid id, OvertimeAction action)
    {
        try { return await service.SubmitAsync(id, action, default); }
        catch (ArgumentException error) when (error.Message.Contains("overlaps an active overtime request")) { return null; }
    }

    private sealed class FilingAccess(OvertimeActor actor) : IOvertimeAccess
    {
        public OvertimeActor Actor { get; set; } = actor;
        public OvertimeActor Require(string permission, bool write) => Actor;
    }

    private sealed class FilingDirectory(Guid employee) : IOvertimeRequestDirectory
    {
        public bool OnLeave { get; set; }
        public Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct) =>
            Task.FromResult<OvertimeEmployeeChoice[]>([new(employee, "E-01", "Employee")]);
        public Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid id, DateOnly date, CancellationToken ct) =>
            Task.FromResult(new OvertimeEmployment(id, "E-01", "Employee", Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, true));
        public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid id, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult(Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).Select(date =>
                new OvertimeScheduleDay(date, true, OvertimeWorkClass.WorkingDay, Guid.NewGuid(), "1", "Afternoon shift",
                    new(date.ToDateTime(new(14, 0)), TimeSpan.FromHours(8)), new(date.ToDateTime(new(22, 0)), TimeSpan.FromHours(8)), null, [])).ToArray());
        public Task<bool> LeaveConflictAsync(Guid company, Guid id, DateOnly date, OvertimeWindow window, TimeZoneInfo zone, CancellationToken ct) =>
            Task.FromResult(OnLeave);
        public Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid id, CancellationToken ct) => Task.FromResult<OvertimeEvidenceChoice[]>([]);
    }
}
