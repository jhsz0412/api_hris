using System.Collections.Concurrent;
using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class ApprovalExecutionSqlServerTests
{
    private static readonly Guid Applicant = OrganizationSeeder.DefaultEmployeeId;
    private static readonly Guid Reviewer = Guid.Parse("51422001-6e4f-4986-a470-000000000001");
    private static readonly Guid Manager = Guid.Parse("51422001-6e4f-4986-a470-000000000002");

    [Fact, Trait("Category", "SqlServer")]
    public async Task ConsumerRecoversLostReceiptsAndAcknowledgesEachOutcomeOnce()
    {
        await using var fixture = await Fixture.CreateAsync(ApprovalMode.Sequential,
            [new(1, "Review", ApprovalCompletionRule.AnyOne, [Reviewer])]);
        await using var scope = fixture.Scope();
        var consumer = scope.ServiceProvider.GetRequiredService<IApprovalConsumerService>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ApprovalOutcomeDispatcher>();

        var approvedInput = fixture.Application();
        var approvedCycle = Cycle(approvedInput);
        Assert.Null(await consumer.GetStatusAsync(approvedCycle, default));
        // The source retries its saved intent after losing the first response.
        var approved = (await consumer.SubmitAsync(approvedInput, default)).Request.RequestId;
        Assert.Equal(approved, (await consumer.SubmitAsync(approvedInput, default)).Request.RequestId);
        Assert.Equal(ApprovalDeliveryStatus.NotReady, (await consumer.GetStatusAsync(approvedCycle, default))!.DeliveryStatus);
        await using var reviewerScope = fixture.Scope(Reviewer);
        var inbox = reviewerScope.ServiceProvider.GetRequiredService<ApprovalInboxService>();
        var assignment = Assert.Single((await inbox.ListAsync(history: false, 0, 25, default)).Items);
        Assert.Equal(approved, assignment.RequestId);
        Assert.Equal("System Administrator", (await inbox.GetAsync(Company.DefaultId, approved, default)).Applicant.Name);
        var approvalTask = Assert.Single((await fixture.StateAsync(approved)).Levels[0].Tasks);
        await fixture.ActAsync(Reviewer, approved, approvalTask.TaskId);
        Assert.Empty((await inbox.ListAsync(history: false, 0, 25, default)).Items);
        Assert.Equal(assignment.Id, Assert.Single((await inbox.ListAsync(history: true, 0, 25, default)).Items).Id);
        fixture.Source.LoseNextAcknowledgment();
        Assert.Equal(0, await dispatcher.DispatchAsync(default));
        var awaiting = (await consumer.GetStatusAsync(approvedCycle, default))!;
        Assert.Equal(ApprovalRequestStatus.Approved, awaiting.Request.Status);
        Assert.Equal(ApprovalDeliveryStatus.AwaitingConsumer, awaiting.DeliveryStatus);
        Assert.Equal(1, await fixture.Source.AppliedCountAsync());
        Assert.Equal(0, await dispatcher.DispatchAsync(default));

        fixture.Clock.Advance(TimeSpan.FromSeconds(6));
        await using (var otherWorker = fixture.Scope())
        {
            var competitor = otherWorker.ServiceProvider.GetRequiredService<ApprovalOutcomeDispatcher>();
            var counts = await Task.WhenAll(dispatcher.DispatchAsync(default), competitor.DispatchAsync(default));
            Assert.Equal(1, counts.Sum());
        }
        Assert.Equal(1, await fixture.Source.AppliedCountAsync());
        var applied = (await consumer.GetStatusAsync(approvedCycle, default))!;
        Assert.Equal(ApprovalDeliveryStatus.Applied, applied.DeliveryStatus);
        Assert.NotNull(applied.AppliedAtUtc);

        var rejectedInput = fixture.Application();
        var rejected = (await consumer.SubmitAsync(rejectedInput, default)).Request.RequestId;
        await fixture.ActAsync(Reviewer, rejected, Assert.Single((await fixture.StateAsync(rejected)).Levels[0].Tasks).TaskId,
            ApprovalDecision.Reject, "Needs an amended timesheet.");
        var retry = rejectedInput with { SubmissionKey = Guid.NewGuid() };
        fixture.Source.RememberIntent(retry.SourceRecordId, retry.SubmissionKey);
        var retryCycle = Cycle(retry);
        var cancelled = (await consumer.SubmitAsync(retry, default)).Request.RequestId;
        Assert.NotEqual(rejected, cancelled);
        Assert.Equal(ApprovalRequestStatus.Cancelled, (await consumer.CancelAsync(retryCycle, default)).Request.Status);
        Assert.Equal(ApprovalDeliveryStatus.AwaitingConsumer, (await consumer.CancelAsync(retryCycle, default)).DeliveryStatus);
        var store = scope.ServiceProvider.GetRequiredService<IApprovalOutcomeStore>();
        var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var rejectedEventId = await db.OutboxMessages.Where(item => item.RequestId == rejected).Select(item => item.Id).SingleAsync();
        var leaseTime = fixture.Clock.GetUtcNow().UtcDateTime;
        var abandonedLease = await store.TryLeaseAsync(rejectedEventId, leaseTime, leaseTime.AddMinutes(2), default);
        Assert.NotNull(abandonedLease);
        Assert.Equal(1, await dispatcher.DispatchAsync(default));
        Assert.Equal(ApprovalDeliveryStatus.AwaitingConsumer, (await consumer.GetStatusAsync(Cycle(rejectedInput), default))!.DeliveryStatus);
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await dispatcher.DispatchAsync(default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CompleteAsync(abandonedLease, fixture.Clock.GetUtcNow().UtcDateTime, default));
        Assert.Equal(ApprovalDeliveryStatus.Applied, (await consumer.GetStatusAsync(Cycle(rejectedInput), default))!.DeliveryStatus);
        Assert.Equal(ApprovalDeliveryStatus.Applied, (await consumer.GetStatusAsync(retryCycle, default))!.DeliveryStatus);
        Assert.Equal(3, await fixture.Source.AppliedCountAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            consumer.GetStatusAsync(approvedCycle with { ApplicantEmployeeId = Reviewer }, default));
        await using var foreign = fixture.Scope(company: fixture.OtherCompany);
        var otherConsumer = foreign.ServiceProvider.GetRequiredService<IApprovalConsumerService>();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            otherConsumer.GetStatusAsync(approvedCycle with { CompanyId = fixture.OtherCompany }, default));

        static ApprovalSourceCycle Cycle(ApprovalSubmission input) =>
            new(input.CompanyId, input.ApplicationTypeCode, input.SourceRecordId, input.ApplicantEmployeeId, input.SubmissionKey);
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task SubmissionAndParallelDecisionsAreIdempotentAndPreserveTheWorkflowSnapshot()
    {
        await using var fixture = await Fixture.CreateAsync(ApprovalMode.Parallel,
            [new(1, "Review", ApprovalCompletionRule.AnyOne, [Applicant, Reviewer]),
             new(2, "Sign off", ApprovalCompletionRule.AllRequired, [Reviewer, Manager])]);
        var input = fixture.Application();
        var submissions = await Task.WhenAll(fixture.SubmitAsync(input), fixture.SubmitAsync(input));
        Assert.Single(submissions, result => result.IsReplay);
        var request = submissions[0].Request;
        Assert.Equal(request.RequestId, submissions[1].Request.RequestId);
        Assert.Equal(1, request.WorkflowVersion);
        await fixture.ReviseWorkflowAsync();

        var state = await fixture.StateAsync(request.RequestId);
        Assert.All(state.Levels, level => Assert.Equal(ApprovalLevelStatus.Active, level.Status));
        Assert.Equal("Review", state.Levels[0].Name);
        var review = Assert.Single(state.Levels[0].Tasks);
        Assert.Equal(Reviewer, review.ApproverEmployeeId);
        var manager = state.Levels[1].Tasks.Single(task => task.ApproverEmployeeId == Manager);
        var reviewer = state.Levels[1].Tasks.Single(task => task.ApproverEmployeeId == Reviewer);
        Assert.Equal(ApprovalRequestStatus.Pending, state.Request.Status);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.ActAsync(Manager, request.RequestId, review.TaskId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.ActAsync(Reviewer, request.RequestId, review.TaskId, canDecide: false));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            fixture.ActAsync(Reviewer, request.RequestId, review.TaskId, company: fixture.OtherCompany));

        var results = await Task.WhenAll(
            fixture.ActAsync(Reviewer, request.RequestId, review.TaskId, comment: " Ready "),
            fixture.ActAsync(Reviewer, request.RequestId, review.TaskId, comment: "Ready"),
            fixture.ActAsync(Reviewer, request.RequestId, reviewer.TaskId));
        Assert.Single(results, result => result.IsReplay);
        Assert.All(results, result => Assert.Equal(ApprovalRequestStatus.Pending, result.Request.Status));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.ActAsync(Reviewer, request.RequestId, review.TaskId, ApprovalDecision.Reject, "Different decision"));
        var final = await fixture.ActAsync(Manager, request.RequestId, manager.TaskId);
        Assert.Equal(ApprovalRequestStatus.Approved, final.Request.Status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.CancelAsync(Applicant, request.RequestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.SubmitAsync(input with { SubmissionKey = Guid.NewGuid() }));
        fixture.Source.SetCanSubmit(input.SourceRecordId, false);
        Assert.Equal(ApprovalRequestStatus.Approved, (await fixture.SubmitAsync(input)).Request.Status);

        await using var inspection = fixture.Scope();
        var db = inspection.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var audit = await db.AuditEvents.Where(item => item.RequestId == request.RequestId).ToArrayAsync();
        Assert.Single(audit, item => item.EventType == ApprovalEventType.RequestSubmitted);
        Assert.Equal(3, audit.Count(item => item.EventType == ApprovalEventType.TaskApproved));
        Assert.Single(audit, item => item.EventType == ApprovalEventType.RequestApproved);
        Assert.Equal(ApprovalEventType.RequestApproved, (await db.OutboxMessages.SingleAsync()).EventType);
        Assert.Equal(3, (await db.Requests.SingleAsync()).DecisionCount);
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task SequentialCancellationAndRejectionCloseRemainingWorkAndExposeUnavailableApprovers()
    {
        await using var fixture = await Fixture.CreateAsync(ApprovalMode.Sequential,
            [new(1, "Review", ApprovalCompletionRule.AllRequired, [Reviewer, Manager]),
             new(2, "Sign off", ApprovalCompletionRule.AnyOne, [Reviewer, Manager])]);
        var input = fixture.Application();
        var id = (await fixture.SubmitAsync(input)).Request.RequestId;
        var state = await fixture.StateAsync(id);
        Assert.Equal(ApprovalLevelStatus.Waiting, state.Levels[1].Status);
        var manager = state.Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Manager);
        var reviewer = state.Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Reviewer);
        var waiting = state.Levels[1].Tasks.Single(task => task.ApproverEmployeeId == Reviewer);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.ActAsync(Reviewer, id, waiting.TaskId));
        await fixture.ActAsync(Reviewer, id, reviewer.TaskId);
        Assert.Equal(ApprovalLevelStatus.Waiting, (await fixture.StateAsync(id)).Levels[1].Status);
        await fixture.ActAsync(Manager, id, manager.TaskId);
        var active = await fixture.StateAsync(id);
        Assert.Equal(ApprovalLevelStatus.Active, active.Levels[1].Status);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.ActAsync(Reviewer, id, waiting.TaskId, ApprovalDecision.Reject, " "));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.CancelAsync(Reviewer, id));
        var rejected = await fixture.ActAsync(Reviewer, id, waiting.TaskId, ApprovalDecision.Reject, "Incorrect hours");
        Assert.Equal(ApprovalRequestStatus.Rejected, rejected.Request.Status);
        Assert.True((await fixture.ActAsync(Reviewer, id, waiting.TaskId, ApprovalDecision.Reject, "Incorrect hours")).IsReplay);
        var completed = await fixture.StateAsync(id);
        Assert.Equal(ApprovalLevelStatus.Approved, completed.Levels[0].Status);
        Assert.Equal(ApprovalLevelStatus.Rejected, completed.Levels[1].Status);
        Assert.Equal(ApprovalTaskStatus.Closed, completed.Levels[1].Tasks.Single(task => task.ApproverEmployeeId == Manager).Status);

        var replacement = (await fixture.SubmitAsync(input with { SubmissionKey = Guid.NewGuid() })).Request.RequestId;
        Assert.NotEqual(id, replacement);
        var newState = await fixture.StateAsync(replacement);
        var keep = newState.Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Reviewer);
        await fixture.ActAsync(Reviewer, replacement, keep.TaskId);

        await fixture.ArchiveAsync(Manager);
        var blocked = await fixture.StateAsync(replacement);
        Assert.Equal(ApprovalRequestStatus.Pending, blocked.Request.Status);
        Assert.True(blocked.IsBlocked);
        Assert.False(blocked.Levels[1].IsBlocked); // The waiting Any One level still has an available approver.
        Assert.True(blocked.Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Manager).IsUnavailable);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.ActAsync(Manager, replacement, blocked.Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Manager).TaskId));

        var cancelled = await fixture.CancelAsync(Guid.Empty, replacement, canCancelAny: true);
        Assert.Equal(ApprovalRequestStatus.Cancelled, cancelled.Status);
        await fixture.CancelAsync(Applicant, replacement);
        var cancelledState = await fixture.StateAsync(replacement);
        Assert.False(cancelledState.IsBlocked);
        Assert.All(cancelledState.Levels, level => Assert.Equal(ApprovalLevelStatus.Closed, level.Status));
        Assert.Equal(ApprovalTaskStatus.Approved, cancelledState.Levels[0].Tasks.Single(task => task.TaskId == keep.TaskId).Status);

        await using var inspection = fixture.Scope();
        var db = inspection.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        Assert.Equal(2, await db.OutboxMessages.CountAsync());
        Assert.Single(await db.AuditEvents.Where(item => item.EventType == ApprovalEventType.RequestCancelled).ToArrayAsync());
        Assert.Single(await db.AuditEvents.Where(item => item.EventType == ApprovalEventType.TaskRejected).ToArrayAsync());
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task InvalidSourcesAndFailedWritesDoNotLeaveRequestsDecisionsOrEvents()
    {
        await using var fixture = await Fixture.CreateAsync(ApprovalMode.Sequential,
            [new(1, "Review", ApprovalCompletionRule.AnyOne, [Reviewer, Manager])]);
        var input = fixture.Application();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => fixture.SubmitAsync(input with { ApplicantEmployeeId = Reviewer }));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => fixture.SubmitAsync(input with { SourceRecordId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.SubmitAsync(input with { ApplicationTypeCode = "LEAVE" }));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.SubmitAsync(input with { SubmissionKey = Guid.Empty }));

        await using var scope = fixture.Scope();
        var submitter = scope.ServiceProvider.GetRequiredService<ApprovalSubmissionService>();
        fixture.Failure.FailNextSave();
        await Assert.ThrowsAsync<TestWriteFailure>(() => submitter.SubmitAsync(input, default));
        await using var inspection = fixture.Scope();
        var db = inspection.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        Assert.False(await db.Requests.AnyAsync());
        Assert.False(await db.AuditEvents.AnyAsync());
        Assert.False(await db.OutboxMessages.AnyAsync());

        var id = (await submitter.SubmitAsync(input, default)).Request.RequestId;
        var other = fixture.Application() with { SubmissionKey = input.SubmissionKey };
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.SubmitAsync(other));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.SubmitAsync(input with { SubmissionKey = Guid.NewGuid() }));

        var task = (await fixture.StateAsync(id)).Levels[0].Tasks.Single(task => task.ApproverEmployeeId == Reviewer);
        await using var approverScope = fixture.Scope(Reviewer);
        var approver = approverScope.ServiceProvider.GetRequiredService<ApprovalTaskService>();
        fixture.Failure.FailNextSave();
        await Assert.ThrowsAsync<TestWriteFailure>(() => approver.DecideAsync(id, task.TaskId, ApprovalDecision.Approve, null, default));
        var pending = await fixture.StateAsync(id);
        Assert.Equal(ApprovalRequestStatus.Pending, pending.Request.Status);
        Assert.All(pending.Levels[0].Tasks, item => Assert.Equal(ApprovalTaskStatus.Pending, item.Status));
        Assert.Equal(2, await db.AuditEvents.CountAsync());
        Assert.False(await db.OutboxMessages.AnyAsync());

        var success = await approver.DecideAsync(id, task.TaskId, ApprovalDecision.Approve, null, default);
        Assert.Equal(ApprovalRequestStatus.Approved, success.Request.Status);
        Assert.False(success.IsReplay);
        var done = await fixture.StateAsync(id);
        Assert.Equal(ApprovalTaskStatus.Closed, done.Levels[0].Tasks.Single(item => item.ApproverEmployeeId == Manager).Status);
        Assert.Single(await db.OutboxMessages.ToArrayAsync());

        await fixture.ReviseWorkflowAsync(onlyApplicantApproves: true);
        var invalid = await Assert.ThrowsAsync<ApprovalSubmissionRejectedException>(() => fixture.SubmitAsync(fixture.Application()));
        Assert.Contains("no eligible approvers", invalid.Message);
        Assert.Single(await db.Requests.ToArrayAsync());
    }

    private sealed class Fixture(ServiceProvider provider, TestSource source, FailAfterSave failure, TestClock clock) : IAsyncDisposable
    {
        public TestSource Source { get; } = source;
        public FailAfterSave Failure { get; } = failure;
        public TestClock Clock { get; } = clock;
        public Guid OtherCompany { get; private set; }

        public static async Task<Fixture> CreateAsync(ApprovalMode mode, ApprovalLevelDefinition[] levels)
        {
            var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_ExecutionTest_"
                + Guid.NewGuid().ToString("N");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:HrisSys"] = connection }).Build();
            var source = new TestSource(connection);
            var failure = new FailAfterSave();
            var clock = new TestClock();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddOrganizationInfrastructure(configuration);
            services.AddApprovalsInfrastructure(configuration);
            services.AddDbContext<ApprovalsDbContext>(options => options.AddInterceptors(failure));
            services.AddScoped<TestAccess>();
            services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<TestAccess>());
            services.AddScoped<IApprovalExecutionAccess>(sp => sp.GetRequiredService<TestAccess>());
            services.AddScoped<IApprovalAccess>(sp => sp.GetRequiredService<TestAccess>());
            services.AddScoped<IApprovalInboxAccess>(sp => sp.GetRequiredService<TestAccess>());
            services.AddSingleton<IApprovalSubmissionSource>(source);
            services.AddSingleton<IApprovalOutcomeHandler>(source);
            services.AddSingleton<TimeProvider>(clock);
            var fixture = new Fixture(services.BuildServiceProvider(), source, failure, clock);
            try
            {
                await fixture.SeedAsync(mode, levels);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public AsyncServiceScope Scope(Guid? employeeId = null, Guid? company = null, bool canDecide = true, bool canCancelAny = false)
        {
            var scope = provider.CreateAsyncScope();
            var access = scope.ServiceProvider.GetRequiredService<TestAccess>();
            access.EmployeeId = employeeId ?? Applicant;
            access.CompanyId = company ?? Company.DefaultId;
            access.CanDecide = canDecide;
            access.CanCancelAny = canCancelAny;
            return scope;
        }

        public ApprovalSubmission Application()
        {
            var id = Guid.NewGuid();
            var key = Guid.NewGuid();
            Source.Add(id);
            Source.RememberIntent(id, key);
            return new(Company.DefaultId, "OVERTIME", id, Applicant, key);
        }

        public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission input)
        {
            await using var scope = Scope();
            return await scope.ServiceProvider.GetRequiredService<ApprovalSubmissionService>().SubmitAsync(input, default);
        }

        public async Task<ApprovalExecutionState> StateAsync(Guid id)
        {
            await using var scope = Scope();
            return await scope.ServiceProvider.GetRequiredService<ApprovalTaskService>().GetStateAsync(id, default);
        }

        public async Task<ApprovalDecisionResult> ActAsync(Guid employee, Guid requestId, Guid taskId,
            ApprovalDecision decision = ApprovalDecision.Approve, string? comment = null, bool canDecide = true, Guid? company = null)
        {
            await using var scope = Scope(employee, company, canDecide);
            return await scope.ServiceProvider.GetRequiredService<ApprovalTaskService>()
                .DecideAsync(requestId, taskId, decision, comment, default);
        }

        public async Task<ApprovalRequestReceipt> CancelAsync(Guid employee, Guid requestId, bool canCancelAny = false)
        {
            await using var scope = Scope(employee, canCancelAny: canCancelAny);
            return await scope.ServiceProvider.GetRequiredService<ApprovalTaskService>().CancelAsync(requestId, default);
        }

        public async Task ArchiveAsync(Guid employee)
        {
            await using var scope = Scope();
            var db = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = db.BeginSetupScope();
            var employment = await db.Employees.SingleAsync(item => item.Id == employee);
            employment.Archive(Guid.NewGuid());
            await db.SaveChangesAsync();
        }

        public async Task ReviseWorkflowAsync(bool onlyApplicantApproves = false)
        {
            await using var scope = Scope();
            var service = scope.ServiceProvider.GetRequiredService<ApprovalWorkflowService>();
            var workflow = Assert.Single(await service.ListAsync(default));
            var details = await service.GetAsync(workflow.Id, default);
            await service.SaveAsync(workflow.Id, new(workflow.ApplicationTypeCode, workflow.Code, "New revision",
                ApprovalMode.Sequential, details.MaximumLevels, workflow.CoverageMode, workflow.EffectiveFrom, workflow.EffectiveTo,
                details.Levels.Select(level => level with
                {
                    Name = "Revised level",
                    ApproverEmployeeIds = onlyApplicantApproves ? [Applicant] : level.ApproverEmployeeIds
                }).ToArray(), details.CoverageIds, details.RowVersion), default);
        }

        private async Task SeedAsync(ApprovalMode mode, ApprovalLevelDefinition[] levels)
        {
            await using var scope = Scope();
            var organization = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            var db = scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            var other = new Company { Code = "OTHER", LegalName = "Other", DisplayName = "Other" };
            using (organization.BeginSetupScope())
            {
                organization.Companies.Add(other);
                organization.Employees.AddRange(Employee(Reviewer, "REVIEWER"), Employee(Manager, "MANAGER"));
                await organization.SaveChangesAsync();
            }
            OtherCompany = other.Id;

            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE dbo.TestApprovalReceipts (EventId uniqueidentifier NOT NULL PRIMARY KEY);
                CREATE TABLE dbo.TestApprovalResult (
                    RequestId uniqueidentifier NOT NULL PRIMARY KEY, CompanyId uniqueidentifier NOT NULL,
                    SourceRecordId uniqueidentifier NOT NULL, Outcome int NOT NULL);
                """);
            await db.Database.ExecuteSqlRawAsync("UPDATE [Approvals].[ApplicationTypes] SET [IsConsumerAvailable] = 1 WHERE [Code] = 'OVERTIME'");
            var type = await db.ApplicationTypes.SingleAsync(item => item.Code == "OVERTIME");
            var now = DateTime.UtcNow;
            var workflow = ApprovalWorkflow.Create(Company.DefaultId, type, "EXEC", "Execution test", 1, mode, levels.Length,
                ApprovalCoverageMode.AllEmployees, true, DateOnly.FromDateTime(now).AddDays(-1), null, levels, [], now);
            db.Workflows.Add(workflow);
            await db.SaveChangesAsync();
        }

        private static Employee Employee(Guid id, string code)
        {
            var employment = new Employee
            {
                Id = id, CompanyId = Company.DefaultId, EmployeeNumber = code, FirstName = code, LastName = "Test",
                DepartmentId = OrganizationSeeder.AdminDepartmentId, PositionId = OrganizationSeeder.ManagerPositionId,
                EmploymentTypeId = OrganizationSeeder.PermanentTypeId, EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
                OriginalHireDate = new DateOnly(2020, 1, 1), CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
            };
            employment.Validate();
            return employment;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var scope = Scope();
                await scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>().Database.EnsureDeletedAsync();
            }
            finally
            {
                await provider.DisposeAsync();
            }
        }
    }

    private sealed class TestAccess : ICompanyContext, IApprovalAccess, IApprovalExecutionAccess, IApprovalInboxAccess
    {
        public Guid? CompanyId { get; set; }
        public Guid EmployeeId { get; set; }
        public bool CanDecide { get; set; }
        public bool CanCancelAny { get; set; }
        public bool CanReadCompany(Guid companyId) => companyId == CompanyId;
        public bool CanWriteCompany(Guid companyId) => companyId == CompanyId;
        ApprovalActor IApprovalAccess.RequireCompany(bool management) => Actor();
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) => new(Actor(), CanDecide, true, CanCancelAny);
        ApprovalInboxEmployment[] IApprovalInboxAccess.ReadEmployments(bool singleCompany) =>
            [new(CompanyId!.Value, EmployeeId, CanDecide)];
        private ApprovalActor Actor() => new(CompanyId!.Value, Guid.NewGuid(),
            EmployeeId == Guid.Empty ? null : EmployeeId, Guid.NewGuid());
    }

    private sealed class TestSource(string connection) : IApprovalSubmissionSource, IApprovalOutcomeHandler
    {
        private readonly ConcurrentDictionary<Guid, bool> records = new();
        private readonly ConcurrentDictionary<(Guid Source, Guid Key), byte> intents = new();
        private int loseAcknowledgment;
        public string ApplicationTypeCode => "OVERTIME";

        public void Add(Guid id) => records.TryAdd(id, true);
        public void RememberIntent(Guid source, Guid key) => intents.TryAdd((source, key), 0);
        public void SetCanSubmit(Guid id, bool ready) => records[id] = ready;

        public Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct) =>
            Task.FromResult(companyId == Company.DefaultId && records.TryGetValue(sourceRecordId, out var ready)
                ? new ApprovalSourceRecord(companyId, sourceRecordId, Applicant, ready, ActorEmployeeId: Applicant, CanCancel: true)
                : null);

        public void LoseNextAcknowledgment() => Interlocked.Exchange(ref loseAcknowledgment, 1);

        public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
        {
            if (outcome.CompanyId != Company.DefaultId || outcome.ApplicantEmployeeId != Applicant ||
                outcome.ApplicationTypeCode != ApplicationTypeCode || !intents.ContainsKey((outcome.SourceRecordId, outcome.SubmissionKey)))
                throw new InvalidOperationException("Unknown consumer application.");
            await using var db = new SqlConnection(connection);
            await db.OpenAsync(ct);
            await using var transaction = (SqlTransaction)await db.BeginTransactionAsync(ct);
            await using var command = new SqlCommand("""
                IF NOT EXISTS (SELECT 1 FROM dbo.TestApprovalReceipts WITH (UPDLOCK, HOLDLOCK) WHERE EventId = @event)
                BEGIN
                    INSERT dbo.TestApprovalReceipts Values (@event);
                    INSERT dbo.TestApprovalResult Values (@request, @company, @source, @outcome);
                END
                """, db, transaction);
            command.Parameters.AddWithValue("@event", outcome.EventId);
            command.Parameters.AddWithValue("@request", outcome.RequestId);
            command.Parameters.AddWithValue("@company", outcome.CompanyId);
            command.Parameters.AddWithValue("@source", outcome.SourceRecordId);
            command.Parameters.AddWithValue("@outcome", (int)outcome.Outcome);
            await command.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
            if (Interlocked.Exchange(ref loseAcknowledgment, 0) == 1)
                throw new TestWriteFailure();
        }

        public async Task<int> AppliedCountAsync()
        {
            await using var db = new SqlConnection(connection);
            await db.OpenAsync();
            await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.TestApprovalResult", db);
            return (int)(await command.ExecuteScalarAsync())!;
        }
    }

    private sealed class TestClock : TimeProvider
    {
        private readonly DateTimeOffset start = DateTimeOffset.UtcNow;
        private long ticks;
        public override DateTimeOffset GetUtcNow() => start.AddTicks(Interlocked.Read(ref ticks));
        public void Advance(TimeSpan duration) => Interlocked.Add(ref ticks, duration.Ticks);
    }

    private sealed class TestWriteFailure : Exception;

    private sealed class FailAfterSave : SaveChangesInterceptor
    {
        private int fail;
        public void FailNextSave() => Interlocked.Exchange(ref fail, 1);

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) => Interlocked.Exchange(ref fail, 0) == 1
                ? throw new TestWriteFailure() : ValueTask.FromResult(result);
    }
}
