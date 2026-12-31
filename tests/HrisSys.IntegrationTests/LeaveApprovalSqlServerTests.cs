using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Leave.Application;
using Leave.Infrastructure;
using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Scheduling.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class LeaveApprovalSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task LeaveReservesOnceAndAppliesRealOutcomesAfterAReceiptIsLost()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_LeaveApprovalTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrganizationInfrastructure(config);
        services.AddApprovalsInfrastructure(config);
        services.AddLeaveInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        services.AddLeaveApprovalIntegration<TestCompany>();
        services.AddSingleton<ICompanyContext, TestCompany>();
        services.AddSingleton<ILeaveAccess, TestAccess>();
        services.AddSingleton<IApprovalAccess, TestAccess>();
        services.AddSingleton<IApprovalExecutionAccess, TestAccess>();
        var clock = new TestClock();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<ReceiptLoss>();
        services.AddScoped<ApprovalConsumerService>();
        services.AddScoped<IApprovalConsumerService, InterruptReceipt>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var organization = sp.GetRequiredService<OrganizationDbContext>();
        var approvals = sp.GetRequiredService<ApprovalsDbContext>();
        var db = sp.GetRequiredService<LeaveDbContext>();
        var employee = OrganizationSeeder.DefaultEmployeeId;

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await approvals.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            await sp.GetRequiredService<SchedulingDbContext>().Database.MigrateAsync();
            var type = await sp.GetRequiredService<LeavePolicyService>().SaveAsync(null,
                new("VAC", "Vacation", null, true, true, false, 0, null, true, true, null, null), default);
            await sp.GetRequiredService<LeaveCalendarService>().SaveWorkweekAsync(new(true, true, true, true, true, false, false, null), default);
            var balances = sp.GetRequiredService<LeaveBalanceService>();
            var start = new DateOnly(2027, 1, 4);
            var period = await balances.SavePeriodAsync(null, new(type.Id, "January", start, start.AddDays(30), null), default);
            await balances.GrantAsync(new(employee, type.Id, period.Id, 4m, "Opening", "grant"), default);
            var drafts = sp.GetRequiredService<LeaveApplicationService>();
            var applicant = sp.GetRequiredService<LeaveSubmissionService>();
            var draft = await drafts.SaveAsync(null, new(type.Id, null, start, start.AddDays(1), null, "Holiday", null), default);

            var blocked = await applicant.SubmitAsync(draft.Application.Id, draft.RowVersion, default);
            Assert.Equal("Draft", blocked.Application.Status);
            Assert.Contains("workflow", blocked.SubmissionError!, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(4m, Assert.Single(await balances.MyBalancesAsync(default)).AvailableDays);
            Assert.Empty(await approvals.Requests.ToArrayAsync());

            var workflows = sp.GetRequiredService<ApprovalWorkflowService>();
            Assert.True((await workflows.OptionsAsync(default)).ApplicationTypes.Single(t => t.Code == "LEAVE").IsConsumerAvailable);
            var workflow = await workflows.SaveAsync(null, new("LEAVE", "VAC", "Leave decision", ApprovalMode.Sequential, 1,
                ApprovalCoverageMode.AllEmployees, start.AddDays(-7), null,
                [new(1, "Review", ApprovalCompletionRule.AnyOne, [employee], true)], [], null), default);
            await workflows.SetStatusAsync(workflow.Workflow.Id, new(true, workflow.RowVersion), default);

            sp.GetRequiredService<ReceiptLoss>().Interrupt = true;
            var queued = await applicant.SubmitAsync(draft.Application.Id, blocked.RowVersion, default);
            Assert.Equal("SubmissionPending", queued.Application.Status);
            var approvedReader = sp.GetRequiredService<IApprovedLeaveCoverageReader>();
            Assert.Empty(await approvedReader.ReadApprovedAsync(Company.DefaultId, employee, start, start.AddDays(1), default));
            Assert.Equal(2m, Assert.Single(await balances.MyBalancesAsync(default)).ReservedDays);
            var request = await approvals.Requests.AsNoTracking().Include(r => r.Levels).ThenInclude(l => l.Tasks).SingleAsync();
            Assert.Equal("Review", Assert.Single((await applicant.ProgressAsync(draft.Application.Id, default))!.Levels).Name);
            var duplicate = await applicant.SubmitAsync(draft.Application.Id, blocked.RowVersion, default);
            Assert.Equal("SubmissionPending", duplicate.Application.Status);
            Assert.Equal(2m, Assert.Single(await balances.MyBalancesAsync(default)).ReservedDays);
            var decision = sp.GetRequiredService<ApprovalTaskService>();
            await decision.DecideAsync(request.Id, request.Levels[0].Tasks[0].Id, ApprovalDecision.Approve, null, default);
            var outbox = sp.GetRequiredService<IApprovalOutcomeStore>();
            var now = clock.GetUtcNow().UtcDateTime;
            var outcomeId = Assert.Single(await outbox.DueAsync(["LEAVE"], now, 10, default));
            var lease = (await outbox.TryLeaseAsync(outcomeId, now, now.AddSeconds(1), default))!;
            var handler = sp.GetServices<IApprovalOutcomeHandler>().Single(x => x.ApplicationTypeCode == "LEAVE");
            await handler.ApplyAsync(lease.Outcome, default);
            await handler.ApplyAsync(lease.Outcome, default);
            var approved = await drafts.GetAsync(draft.Application.Id, default);
            Assert.Equal("Approved", approved.Application.Status);
            var approvedCoverage = await approvedReader.ReadApprovedAsync(Company.DefaultId, employee, start, start.AddDays(1), default);
            Assert.Equal(2, approvedCoverage.Length);
            Assert.All(approvedCoverage, row => Assert.True(row.IsPaid));
            var admin = sp.GetRequiredService<LeaveAdministrationService>();
            Assert.Equal(2, (await admin.CalendarAsync(null, start, start.AddDays(1), default)).Length);
            Assert.Equal(1, (await admin.OverviewAsync(null, default)).Applications.Upcoming);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                approvedReader.ReadApprovedAsync(Guid.NewGuid(), employee, start, start, default));
            Assert.Equal(request.Id, (await db.SubmissionIntents.SingleAsync(i => i.Key == request.SubmissionKey)).RequestId);
            Assert.Single(await db.ApprovalReceipts.ToArrayAsync());
            var balance = Assert.Single(await balances.MyBalancesAsync(default));
            Assert.Equal(0m, balance.ReservedDays);
            Assert.Equal(2m, balance.ConsumedDays);
            Assert.Equal(2m, balance.AvailableDays);

            clock.Advance(TimeSpan.FromMinutes(3));
            await sp.GetRequiredService<LeaveSubmissionProcessor>().ProcessAsync(Company.DefaultId, request.SubmissionKey, default);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            Assert.Equal("Applied", (await applicant.ProgressAsync(draft.Application.Id, default))!.DeliveryStatus);
            Assert.Equal(5, await db.LeaveLedgerEntries.CountAsync());
            var failed = await db.SubmissionIntents.AsNoTracking().SingleAsync(intent => intent.ApplicationId == draft.Application.Id && intent.Error != null);
            await handler.ApplyAsync(new(Guid.NewGuid(), failed.CompanyId, "LEAVE", failed.ApplicationId, failed.EmployeeId,
                Guid.NewGuid(), failed.Key, ApprovalOutcome.Rejected, clock.GetUtcNow().UtcDateTime), default);
            Assert.Equal("Approved", (await drafts.GetAsync(draft.Application.Id, default)).Application.Status);
            Assert.Equal(5, await db.LeaveLedgerEntries.CountAsync());

            var next = await drafts.SaveAsync(null, new(type.Id, null, start.AddDays(2), start.AddDays(2), null, "Follow-up", null), default);
            sp.GetRequiredService<ReceiptLoss>().Interrupt = true;
            Assert.Equal("SubmissionPending", (await applicant.SubmitAsync(next.Application.Id, next.RowVersion, default)).Application.Status);
            var pending = await approvals.Requests.AsNoTracking().Include(r => r.Levels).ThenInclude(l => l.Tasks)
                .SingleAsync(r => r.SourceRecordId == next.Application.Id);
            clock.Advance(TimeSpan.FromMinutes(3));
            await sp.GetRequiredService<LeaveSubmissionProcessor>().ProcessAsync(Company.DefaultId, pending.SubmissionKey, default);
            Assert.Equal("Pending", (await drafts.GetAsync(next.Application.Id, default)).Application.Status);
            Assert.Equal(2, await approvals.Requests.CountAsync());
            await decision.DecideAsync(pending.Id, pending.Levels[0].Tasks[0].Id, ApprovalDecision.Reject, "Coverage needed", default);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            Assert.Equal("Rejected", (await drafts.GetAsync(next.Application.Id, default)).Application.Status);
            Assert.Equal(2m, Assert.Single(await balances.MyBalancesAsync(default)).AvailableDays);

            var hrInput = new ApprovedLeaveCancellationInput(approved.RowVersion, "Employee withdrew request");
            async Task ReverseAsync()
            {
                await using var hr = provider.CreateAsyncScope();
                await hr.ServiceProvider.GetRequiredService<LeaveAdministrationService>().CancelApprovedAsync(draft.Application.Id, hrInput, default);
            }
            clock.Advance(TimeSpan.FromDays(2));
            var cutoff = await Assert.ThrowsAsync<InvalidOperationException>(ReverseAsync);
            Assert.Contains("first leave day", cutoff.Message);
            clock.Advance(TimeSpan.FromDays(-2));
            await Task.WhenAll(ReverseAsync(), ReverseAsync());
            Assert.Single(await db.LeaveLedgerEntries.Where(entry => entry.EntryType == Leave.Domain.LeaveLedgerEntryType.ConsumptionReversal).ToArrayAsync());
            Assert.Equal(4m, Assert.Single(await balances.MyBalancesAsync(default)).AvailableDays);
            Assert.Equal(ApprovalRequestStatus.Approved, await approvals.Requests.AsNoTracking().Where(r => r.Id == request.Id).Select(r => r.Status).SingleAsync());
            Assert.Equal("Cancelled", (await drafts.GetAsync(draft.Application.Id, default)).Application.Status);
            Assert.Empty(await approvedReader.ReadApprovedAsync(Company.DefaultId, employee, start, start.AddDays(1), default));

            var copied = await drafts.SaveAsync(null, new(type.Id, null, start.AddDays(3), start.AddDays(3), null, "Reapply", null),
                default, copyFromId: next.Application.Id);
            Assert.Equal(next.Application.Id, copied.OriginalApplicationId);
            Assert.Equal("Rejected", (await drafts.GetAsync(next.Application.Id, default)).Application.Status);
            Assert.Equal("Pending", (await applicant.SubmitAsync(copied.Application.Id, copied.RowVersion, default)).Application.Status);
            var racing = await approvals.Requests.AsNoTracking().Include(r => r.Levels).ThenInclude(l => l.Tasks)
                .SingleAsync(r => r.SourceRecordId == copied.Application.Id);
            async Task<bool> RaceAsync(bool cancel)
            {
                await using var action = provider.CreateAsyncScope();
                try
                {
                    if (cancel) await action.ServiceProvider.GetRequiredService<LeaveSubmissionService>().CancelPendingAsync(copied.Application.Id, default);
                    else await action.ServiceProvider.GetRequiredService<ApprovalTaskService>().DecideAsync(racing.Id,
                        racing.Levels[0].Tasks[0].Id, ApprovalDecision.Approve, null, default);
                    return true;
                }
                catch (InvalidOperationException) { return false; }
            }
            var competing = await Task.WhenAll(RaceAsync(cancel: true), RaceAsync(cancel: false));
            Assert.Single(competing, success => success);
            Assert.Equal(1m, Assert.Single(await balances.MyBalancesAsync(default)).ReservedDays);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            var completed = await drafts.GetAsync(copied.Application.Id, default);
            Assert.Equal(competing[0] ? "Cancelled" : "Approved", completed.Application.Status);
            Assert.Equal(0m, Assert.Single(await balances.MyBalancesAsync(default)).ReservedDays);

            var remaining = Assert.Single(await balances.MyBalancesAsync(default)).AvailableDays;
            await balances.AdjustAsync(new(employee, type.Id, period.Id, 1m - remaining, "Concurrent submission fixture", "remaining"), default);
            var first = await drafts.SaveAsync(null, new(type.Id, null, start.AddDays(7), start.AddDays(7), null, "First", null), default);
            var second = await drafts.SaveAsync(null, new(type.Id, null, start.AddDays(8), start.AddDays(8), null, "Second", null), default);
            async Task<LeaveApplicationDetails?> TrySubmitAsync(LeaveApplicationDetails ready)
            {
                await using var action = provider.CreateAsyncScope();
                try { return await action.ServiceProvider.GetRequiredService<LeaveSubmissionService>().SubmitAsync(ready.Application.Id, ready.RowVersion, default); }
                catch (InvalidOperationException error) when (error.Message.Contains("insufficient")) { return null; }
            }
            var submissions = await Task.WhenAll(TrySubmitAsync(first), TrySubmitAsync(second));
            Assert.Equal("Pending", Assert.Single(submissions, item => item is not null)!.Application.Status);
            var reconciled = Assert.Single(await balances.MyBalancesAsync(default));
            var ledger = await balances.HistoryAsync(employee, type.Id, period.Id, null, default);
            Assert.Equal(reconciled.ReservedDays, ledger.Sum(entry => entry.ReservedDelta));
            Assert.Equal(reconciled.ConsumedDays, ledger.Sum(entry => entry.ConsumedDelta));
            Assert.Equal(reconciled.AvailableDays, ledger.Sum(entry => entry.GrantedDelta + entry.AdjustedDelta - entry.ConsumedDelta - entry.ReservedDelta));

            var ctoType = await sp.GetRequiredService<LeavePolicyService>().SaveAsync(null,
                new("CTO-TEST", "Overtime CTO", null, true, true, false, 0, null, true, true, null, null), default);
            var ctoPeriod = await balances.SavePeriodAsync(null, new(ctoType.Id, "January CTO", start, start.AddDays(30), null), default);
            var credits = sp.GetRequiredService<ILeaveOvertimeCredits>();
            var cto = new LeaveOvertimeCredit(Company.DefaultId, employee, ctoType.Id, Guid.NewGuid(), Guid.NewGuid(), 0.5m,
                start, start.AddDays(3), "Verified conversion");
            var credited = await credits.CreditAsync(cto, default);
            Assert.Equal(credited, await credits.CreditAsync(cto, default));
            Assert.Equal(0.5m, (await balances.MyBalancesAsync(default)).Single(x => x.LeaveTypeId == ctoType.Id).AvailableDays);
            var balanceStore = sp.GetRequiredService<ILeaveBalanceRepository>();
            var expiringDraft = await drafts.SaveAsync(null,
                new(ctoType.Id, null, start.AddDays(4), start.AddDays(4), null, "After expiration", null), default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => applicant.SubmitAsync(expiringDraft.Application.Id, expiringDraft.RowVersion, default));
            await balanceStore.WriteAsync(Company.DefaultId, LeaveWriteResources.Balances, async () =>
            {
                var account = await balanceStore.GetAccountAsync(Company.DefaultId, employee, ctoType.Id, ctoPeriod.Id, true, default);
                var application = Guid.NewGuid();
                var cycle = Guid.NewGuid();
                balanceStore.AddEntry(account!.Reserve(application, cycle, 0.5m));
                balanceStore.AddEntry(account.Settle(application, cycle, 0.5m, approved: true));
                return true;
            }, default);
            Assert.True((await credits.CloseAsync(Company.DefaultId, cto.SourceId, LeaveOvertimeClosure.Reverse, "Correction", null, default)).RequiresReconciliation);
            var closure = await credits.CloseAsync(Company.DefaultId, cto.SourceId, LeaveOvertimeClosure.Reconcile, "Consumed credit confirmed", 0, default);
            Assert.Equal(closure, await credits.CloseAsync(Company.DefaultId, cto.SourceId, LeaveOvertimeClosure.Reconcile, "Consumed credit confirmed", 0, default));
            Assert.False(await balanceStore.HasExpiredOvertimeCreditAsync(Company.DefaultId, employee, ctoType.Id, ctoPeriod.Id, start.AddDays(4), default));
            Assert.Equal(0m, (await balances.MyBalancesAsync(default)).Single(x => x.LeaveTypeId == ctoType.Id).AvailableDays);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class TestCompany : ICompanyContext, ILeaveRecoveryCompany
    {
        public Guid? CompanyId => Company.DefaultId;
        public bool CanReadCompany(Guid id) => id == CompanyId;
        public bool CanWriteCompany(Guid id) => id == CompanyId;
        public void Select(Guid id) => Assert.Equal(CompanyId, id);
    }

    private sealed class TestAccess : ILeaveAccess, IApprovalAccess, IApprovalExecutionAccess
    {
        public LeaveActor RequireCompany(string permission, bool write) =>
            new(Company.DefaultId, Guid.Empty, OrganizationSeeder.DefaultEmployeeId);
        public ApprovalActor RequireCompany(bool management) =>
            new(Company.DefaultId, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid());
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) =>
            new(RequireCompany(write), CanDecide: true, CanCancelOwn: true, CanCancelAny: true);
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2027, 1, 2, 5, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan amount) => now = now.Add(amount);
    }

    private sealed class ReceiptLoss { public bool Interrupt { get; set; } }

    private sealed class InterruptReceipt(ApprovalConsumerService consumer, ReceiptLoss loss) : IApprovalConsumerService
    {
        public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
        {
            var result = await consumer.SubmitAsync(submission, ct);
            if (!loss.Interrupt) return result;
            loss.Interrupt = false;
            throw new TimeoutException("Approval committed before acknowledgment.");
        }

        public Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct) => consumer.GetStatusAsync(cycle, ct);
        public Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct) => consumer.CancelAsync(cycle, ct);
    }
}
