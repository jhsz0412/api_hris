using Approvals.Application;
using Approvals.Domain;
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
                    new OvertimeRules { AllowAfterShift = true, AllowPartialApproval = true, AllowPaidOvertime = true,
                        Cto = new(Guid.NewGuid(), 1, 1, 480, 180, 30, "Verified company policy"),
                        Rounding = OvertimeRounding.Down, RoundingIncrementMinutes = 5 }));
                return Task.FromResult(true);
            }, default);
            var first = new OvertimeRequestService(access, directory, leftStore,
                new OvertimeFilingValidator(leftStore, directory, TimeProvider.System), TimeProvider.System, new MyOvertimeActivity(access, leftStore, directory));
            var second = new OvertimeRequestService(access, directory, rightStore,
                new OvertimeFilingValidator(rightStore, directory, TimeProvider.System), TimeProvider.System, new MyOvertimeActivity(access, rightStore, directory));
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

            var approvals = new ApprovalGateway();
            var processor = new OvertimeApprovalProcessor(leftStore, approvals, new OvertimeApprovalAttempt(), TimeProvider.System);
            await processor.ProcessAsync(company, winner.Id, default);
            await processor.ProcessAsync(company, winner.Id, default);
            Assert.Equal(1, approvals.Submissions);
            var routed = await first.GetAsync(winner.Id, default);
            Assert.Equal(OvertimeRequestState.UnderApproval, routed.State);
            var partial = new OvertimePartialApproval(Guid.NewGuid(), routed.Version, draft.Start, draft.End.AddMinutes(-45), 5, "Shortened window");
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => first.ProposePartialAsync(winner.Id, partial, default));
            access.Actor = actor with { EmployeeId = Guid.NewGuid(), UserId = Guid.NewGuid() };
            await first.ProposePartialAsync(winner.Id, partial, default);
            var cycle = await leftStore.RequestAsync(company, winner.Id, false, default);
            var outcome = new ApprovalOutcomeV1(Guid.NewGuid(), company, ApprovalApplicationType.Overtime, winner.Id,
                employee, approvals.Receipt.RequestId, cycle!.SubmissionKey!.Value, ApprovalOutcome.Approved, DateTime.UtcNow);
            var handler = new OvertimeApprovalOutcomeHandler(leftStore, new RecoveryScope(), TimeProvider.System);
            await handler.ApplyAsync(outcome, default);
            await handler.ApplyAsync(outcome, default);
            var authorized = await first.GetAsync(winner.Id, default);
            Assert.Equal(OvertimeRequestState.Approved, authorized.State);
            Assert.Equal(105, authorized.Plan.RequestedMinutes);
            Assert.Equal(70, authorized.Authorization?.Minutes);
            Assert.Single(authorized.History, x => x.Action == "Approved");

            var verificationClock = new FixedClock(new DateTimeOffset(2027, 4, 2, 0, 0, 0, TimeSpan.Zero));
            var verification = new OvertimeVerificationService(access, leftStore, directory, new AttendanceEvidence(),
                new OvertimeFilingValidator(leftStore, directory, verificationClock), verificationClock);
            var actual = new OvertimeVerificationInput(Guid.NewGuid(), 0, employee, workDate, draft.Start, draft.End,
                draft.UnpaidBreakMinutes, false, false, false, "Verified work evidence from the shift supervisor", [], []);
            var held = await verification.RecordAsync(winner.Id, actual, default);
            Assert.Equal(OvertimeVerificationOutcome.RequiresReview, held.Record.Outcome);
            Assert.Equal(107, held.Snapshot.ActualMinutes);
            Assert.Equal(0, held.Record.VerifiedMinutes);
            Assert.Equal(1, (await verification.RecordAsync(winner.Id, actual, default)).Version);
            access.Actor = actor with { EmployeeId = Guid.NewGuid(), UserId = Guid.NewGuid() };
            var verified = await verification.RecordAsync(winner.Id, actual with
            {
                Version = 1, OperationId = Guid.NewGuid(), ResolveReview = true, Remarks = "Confirmed full actual overtime after independent review"
            }, default);
            Assert.Equal(107, verified.Record.VerifiedMinutes);
            Assert.Equal(OvertimeVerificationOutcome.Verified, verified.Record.Outcome);
            var duplicate = await verification.RecordAsync(Guid.NewGuid(), actual with { OperationId = Guid.NewGuid() }, default);
            Assert.Equal(0, duplicate.Record.VerifiedMinutes);
            Assert.Contains(duplicate.Snapshot.ReviewIssues, x => x.Contains("already verified"));
            var credits = new CtoLedger();
            var compensation = new OvertimeCompensationService(access, leftStore, directory, credits, verificationClock);
            var prepare = new PrepareOvertimeCompensation(Guid.NewGuid(), verified.Version, OvertimeCompensationKind.Payroll, "Authorized payroll", null);
            var payroll = await compensation.PrepareAsync(winner.Id, prepare, default);
            Assert.Equal(payroll.Id, (await compensation.PrepareAsync(winner.Id, prepare, default)).Id);
            Assert.Equal(107, Assert.Single(await compensation.PendingPayrollAsync(0, default)).EligibleMinutes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => verification.ReopenAsync(winner.Id, new(Guid.NewGuid(), 2, "Correction"), default));
            var cto = prepare with { OperationId = Guid.NewGuid(), Kind = OvertimeCompensationKind.Cto, AuthorizationReference = "Confirmed election" };
            await Assert.ThrowsAsync<InvalidOperationException>(() => compensation.PrepareAsync(winner.Id, cto, default));
            var handedOff = await compensation.ChangeAsync(winner.Id, payroll.Id,
                new(Guid.NewGuid(), 1, OvertimeCompensationAction.HandOff, "Export confirmed", "Payroll batch 1", null), default);
            Assert.Empty(await compensation.PendingPayrollAsync(0, default));
            await Assert.ThrowsAsync<ArgumentException>(() => compensation.ChangeAsync(winner.Id, payroll.Id,
                new(Guid.NewGuid(), handedOff.Version, OvertimeCompensationAction.ConfirmSettlement, "No confirmation", null, null), default));
            await compensation.ChangeAsync(winner.Id, payroll.Id,
                new(Guid.NewGuid(), handedOff.Version, OvertimeCompensationAction.Reverse, "Reversed by payroll", "Correction 1", null), default);
            var ctoIntent = await compensation.PrepareAsync(winner.Id, cto, default);
            Assert.Equal(0.22m, ctoIntent.Source.CtoDays);
            var processorCto = new OvertimeCtoProcessor(leftStore, credits, directory, verificationClock);
            await processorCto.ProcessAsync(company, winner.Id, ctoIntent.Id, default);
            await processorCto.ProcessAsync(company, winner.Id, ctoIntent.Id, default);
            Assert.Equal(1, credits.Credits);
            var credited = (await compensation.HistoryAsync(winner.Id, default)).Last(x => x.Id == ctoIntent.Id);
            await compensation.ChangeAsync(winner.Id, ctoIntent.Id,
                new(Guid.NewGuid(), credited.Version, OvertimeCompensationAction.Reverse, "Undo credit", null, null), default);
            await processorCto.ProcessAsync(company, winner.Id, ctoIntent.Id, default);
            var reopened = await verification.ReopenAsync(winner.Id, new(Guid.NewGuid(), 2, "Correcting a break entry"), default);
            Assert.Equal(OvertimeVerificationOutcome.RequiresReview, reopened.Record.Outcome);
            var detail = await verification.DetailAsync(winner.Id, default);
            Assert.Equal(new[] { 0, 107, 0 }, detail.History.Select(x => x.Record.VerifiedMinutes));
            Assert.Empty(await first.ListAsync(null, null, null, 0, default, self: true));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => first.GetAsync(winner.Id, default, self: true));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => first.SaveAsync(Guid.NewGuid(), new(Guid.NewGuid(), 0, draft), default, self: true));
            access.Actor = actor;
            var mine = await first.GetAsync(winner.Id, default, self: true);
            Assert.Equal(107, mine.Progress?.ActualMinutes);
            Assert.Null(mine.ReviewReason);
            Assert.Null(mine.Plan.PolicyRules);
            var reporting = new OvertimeReportingService(access, directory, leftStore, verificationClock);
            var overview = await reporting.OverviewAsync(workDate, workDate.AddDays(1), employee, null, null, default);
            Assert.Equal(105, overview.Total.RequestedMinutes);
            Assert.Equal(70, overview.Total.ApprovedMinutes);
            Assert.Equal(0, overview.Total.VerifiedMinutes);
            Assert.Equal(2, overview.Counts.NeedsVerificationReview);
            Assert.Equal(2, (await reporting.EmployeeHistoryAsync(employee, default)).ActualWork.Length);
            Assert.Equal("Historical department", Assert.Single(overview.Departments).Label);
            Assert.Equal("Historical department", Assert.Single(overview.DepartmentOptions).Name);
            Assert.Empty((await reporting.OverviewAsync(workDate, workDate.AddDays(1), null, Guid.NewGuid(), null, default)).Departments);
            Assert.Equal(0, (await reporting.OverviewAsync(workDate, workDate.AddDays(1), Guid.NewGuid(), null, null, default)).Total.RequestedMinutes);
            Assert.Equal(0, (await reporting.OverviewAsync(workDate, workDate.AddDays(1), null, null, OvertimeWorkClass.RestDay, default))
                .Total.RequestedMinutes);
            await Assert.ThrowsAsync<ArgumentException>(() => reporting.OverviewAsync(workDate.AddDays(1), workDate, null, null, null, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => reporting.EmployeeHistoryAsync(Guid.NewGuid(), default));
            var employeeRequests = await first.ListAsync(null, null, null, 0, default, employee: employee);
            Assert.Equal(2, employeeRequests.Length);
            Assert.All(employeeRequests, row => Assert.Equal(employee, row.EmployeeId));
            Assert.Empty(await first.ListAsync(null, null, null, 0, default, employee: Guid.NewGuid()));
            Assert.Empty(await verification.QueueAsync(null, null, 0, default, Guid.NewGuid()));
            var reviewQueue = await verification.QueueAsync(null, null, 0, default, employee, "review");
            Assert.Equal(2, reviewQueue.Length);
            Assert.All(reviewQueue, row => Assert.Equal(OvertimeVerificationOutcome.RequiresReview, row.Outcome));
            Assert.Empty(await verification.QueueAsync(null, null, 0, default, employee, "payroll"));
            await Assert.ThrowsAsync<ArgumentException>(() => verification.QueueAsync(null, null, 0, default, employee, "bogus"));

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
            Task.FromResult(new OvertimeEmployment(id, "E-01", "Employee", Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, true, id));
        public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct) => Task.FromResult(new Dictionary<Guid, string>());
        public Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid id, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult(Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).Select(date =>
                new OvertimeScheduleDay(date, true, OvertimeWorkClass.WorkingDay, Guid.NewGuid(), "1", "Afternoon shift",
                    new(date.ToDateTime(new(14, 0)), TimeSpan.FromHours(8)), new(date.ToDateTime(new(22, 0)), TimeSpan.FromHours(8)), null, [])).ToArray());
        public Task<bool> LeaveConflictAsync(Guid company, Guid id, DateOnly date, OvertimeWindow window, TimeZoneInfo zone, CancellationToken ct) =>
            Task.FromResult(OnLeave);
        public Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid id, CancellationToken ct) => Task.FromResult<OvertimeEvidenceChoice[]>([]);
    }

    private sealed class ApprovalGateway : IApprovalConsumerService
    {
        public ApprovalRequestReceipt Receipt { get; } = new(Guid.NewGuid(), Guid.NewGuid(), 1, ApprovalRequestStatus.Pending);
        public int Submissions { get; private set; }

        public Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
        {
            Submissions++;
            return Task.FromResult(new ApprovalSubmissionResult(Receipt, false));
        }

        public Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct) =>
            Task.FromResult<ApprovalConsumerStatus?>(Submissions == 0 ? null : new(Receipt, DateTime.UtcNow, null, ApprovalDeliveryStatus.NotReady, null));

        public Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class RecoveryScope : IOvertimeRecoveryCompany, IDisposable
    {
        public IDisposable Enter(Guid company) => this;
        public void Dispose() { }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class AttendanceEvidence : IOvertimeAttendanceEvidence
    {
        public Task<OvertimePunch[]> ReadAsync(Guid employee, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<OvertimePunch[]>([]);
    }

    private sealed class CtoLedger : IOvertimeCtoLedger
    {
        public int Credits { get; private set; }

        public Task<OvertimeCtoResult> CreditAsync(Guid sourceId, OvertimeCompensationSnapshot snapshot, DateOnly expiry, string reason, CancellationToken ct)
        {
            Credits++;
            return Task.FromResult(new OvertimeCtoResult(Guid.NewGuid(), expiry, false));
        }
        public Task<OvertimeCtoResult> CloseAsync(Guid company, Guid sourceId, OvertimeCtoClosure closure, string reason, decimal? remainingDays,
            CancellationToken ct) => Task.FromResult(new OvertimeCtoResult(Guid.NewGuid(), new DateOnly(2027, 5, 2), false));
    }
}
