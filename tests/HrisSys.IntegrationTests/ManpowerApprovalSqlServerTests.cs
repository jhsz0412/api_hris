using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Recruitment.Application;
using Recruitment.Domain;
using Recruitment.Infrastructure;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class ManpowerApprovalSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ManpowerRequiresWorkflowAndPreservesApprovalCyclesWhenReturnedAndRetried()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_ManpowerTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var access = new TestAccess();
        var services = new ServiceCollection().AddLogging();
        services.AddOrganizationInfrastructure(config).AddApprovalsInfrastructure(config).AddRecruitmentInfrastructure(config);
        services.AddSingleton<TimeProvider, TestClock>();
        services.AddSingleton<ICompanyContext, TestCompany>();
        services.AddSingleton<IRecruitmentAccess>(access);
        services.AddSingleton<IApprovalAccess>(access);
        services.AddSingleton<IApprovalExecutionAccess>(access);
        services.AddSingleton<IManpowerDirectory, TestDirectory>();
        services.AddSingleton<IManpowerFileStorage, NoFiles>();
        services.AddSingleton<ReceiptLoss>();
        services.AddScoped<ApprovalConsumerService>();
        services.AddScoped<IApprovalConsumerService, InterruptReceipt>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var org = sp.GetRequiredService<OrganizationDbContext>();
        var approvalDb = sp.GetRequiredService<ApprovalsDbContext>();
        var db = sp.GetRequiredService<RecruitmentDbContext>();
        var company = Company.DefaultId;
        var employee = OrganizationSeeder.DefaultEmployeeId;
        try
        {
            await org.Database.MigrateAsync();
            await new OrganizationSeeder(org).SeedAsync();
            await approvalDb.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            await new RecruitmentSeeder(db).SeedAsync([company]);
            var manpower = sp.GetRequiredService<ManpowerService>();
            var options = await manpower.OptionsAsync(true, default);
            var assignment = Assert.Single(options.Positions);
            var details = new ManpowerDetails(assignment.DepartmentId, assignment.PositionId, Assert.Single(options.EmploymentTypes).Id,
                options.Reasons.First().Id, options.Priorities.First().Id, null, "Additional support for the customer team.", 2, options.Today.AddDays(10));
            var draft = await manpower.SaveAsync(null, true, new(details, new(100, 120, "PHP"), false, null), default);
            access.Compensation = false;
            Assert.Null((await manpower.GetAsync(draft.Summary.Id, true, default)).Compensation);
            access.Employee = Guid.NewGuid();
            await Assert.ThrowsAsync<KeyNotFoundException>(() => manpower.GetAsync(draft.Summary.Id, true, default));
            access.Employee = employee;

            var blocked = await manpower.SubmitAsync(draft.Summary.Id, true, new(draft.RowVersion, null), default);
            Assert.Equal("Returned", blocked.Summary.Status);
            Assert.Contains(blocked.History, x => x.Note?.Contains("workflow", StringComparison.OrdinalIgnoreCase) == true);
            Assert.Empty(await approvalDb.Requests.AsNoTracking().ToArrayAsync());

            var workflows = sp.GetRequiredService<ApprovalWorkflowService>();
            var workflow = await workflows.SaveAsync(null, new(ManpowerApprovalSource.Code, "HEADCOUNT", "Review manpower",
                ApprovalMode.Sequential, 1, ApprovalCoverageMode.AllEmployees, options.Today.AddDays(-1), null,
                [new(1, "Review", ApprovalCompletionRule.AnyOne, [employee], true)], [], null), default);
            await workflows.SetStatusAsync(workflow.Workflow.Id, new(true, workflow.RowVersion), default);
            sp.GetRequiredService<ReceiptLoss>().Interrupt = true;
            await Assert.ThrowsAsync<TimeoutException>(() => manpower.SubmitAsync(draft.Summary.Id, true, new(blocked.RowVersion, null), default));
            Assert.Equal("Submitted", (await manpower.GetAsync(draft.Summary.Id, true, default)).Summary.Status);
            await sp.GetRequiredService<ManpowerApprovalProcessor>().ProcessAsync(company, draft.Summary.Id, default);
            var pending = await manpower.GetAsync(draft.Summary.Id, true, default);
            Assert.Equal("UnderApproval", pending.Summary.Status);
            Assert.Equal(1, await approvalDb.Requests.CountAsync());
            Assert.Equal("Review", Assert.Single((await manpower.ApprovalAsync(draft.Summary.Id, true, default))!.Levels!).Name);
            await manpower.CloseAsync(pending.Summary.Id, false, true, new(pending.RowVersion, "Confirm updated hiring plans."), default);
            var dispatcher = sp.GetRequiredService<ApprovalOutcomeDispatcher>();
            Assert.Equal(1, await dispatcher.DispatchAsync(default));
            var returned = await manpower.GetAsync(draft.Summary.Id, true, default);
            Assert.Equal("Returned", returned.Summary.Status);
            Assert.Contains(returned.History, x => x.Note == "Confirm updated hiring plans.");

            var resubmitted = await manpower.SubmitAsync(draft.Summary.Id, true, new(returned.RowVersion, null), default);
            var duplicate = await manpower.SubmitAsync(draft.Summary.Id, true, new(returned.RowVersion, null), default);
            Assert.NotEqual(pending.ApprovalRequestId, resubmitted.ApprovalRequestId);
            Assert.Equal(resubmitted.ApprovalRequestId, duplicate.ApprovalRequestId);
            var request = await approvalDb.Requests.AsNoTracking().Include(x => x.Levels).ThenInclude(x => x.Tasks)
                .SingleAsync(x => x.Id == resubmitted.ApprovalRequestId);
            await sp.GetRequiredService<ApprovalTaskService>().DecideAsync(request.Id, request.Levels.Single().Tasks.Single().Id,
                ApprovalDecision.Approve, null, default);
            var outbox = sp.GetRequiredService<IApprovalOutcomeStore>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var outcomeId = Assert.Single(await outbox.DueAsync([ManpowerApprovalSource.Code], now, 10, default));
            var lease = (await outbox.TryLeaseAsync(outcomeId, now, now.AddSeconds(10), default))!;
            var handler = sp.GetServices<IApprovalOutcomeHandler>().Single(x => x.ApplicationTypeCode == ManpowerApprovalSource.Code);
            await handler.ApplyAsync(lease.Outcome, default);
            await handler.ApplyAsync(lease.Outcome, default);
            var approved = await manpower.GetAsync(draft.Summary.Id, true, default);
            Assert.Equal("Approved", approved.Summary.Status);
            Assert.Equal(2, approved.Summary.ApprovedHeadcount);
            Assert.Equal(2, await db.ManpowerReceipts.CountAsync());
            Assert.Equal(2, await approvalDb.Requests.CountAsync());
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestCompany : ICompanyContext
    {
        public Guid? CompanyId => Company.DefaultId;
        public bool CanReadCompany(Guid id) => id == CompanyId;
        public bool CanWriteCompany(Guid id) => id == CompanyId;
    }

    private sealed class TestAccess : IRecruitmentAccess, IApprovalAccess, IApprovalExecutionAccess
    {
        public Guid Employee { get; set; } = OrganizationSeeder.DefaultEmployeeId;
        public bool Compensation { get; set; } = true;
        public RecruitmentActor RequireCompany(string permission, bool write) => new(Company.DefaultId, Guid.Empty, Employee);
        public bool HasCompanyPermission(Guid companyId, string permission) => Compensation;
        public ApprovalActor RequireCompany(bool management) => new(Company.DefaultId, Guid.Empty, Employee, Guid.NewGuid());
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) => new(RequireCompany(write), true, true, true);
    }

    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 2, 5, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestDirectory : IManpowerDirectory
    {
        private readonly Guid department = OrganizationSeeder.AdminDepartmentId;
        private readonly Guid position = Guid.NewGuid();
        private readonly Guid type = Guid.NewGuid();

        public Task<ManpowerOrgOptions> OptionsAsync(RecruitmentActor actor, bool mine, CancellationToken ct) =>
            Task.FromResult<ManpowerOrgOptions>(new([new(department, "Administration")], [new(department, position, "Support", 4, 1)],
                [new(type, "Permanent")], [], new(2027, 1, 2)));
    }

    private sealed class NoFiles : IManpowerFileStorage
    {
        public Task<StoredManpowerFile> SaveAsync(Guid companyId, Guid requestId, ManpowerUpload upload, CancellationToken ct) => throw new NotSupportedException();
        public Task<Stream?> OpenAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ReceiptLoss { public bool Interrupt { get; set; } }

    private sealed class InterruptReceipt(ApprovalConsumerService consumer, ReceiptLoss loss) : IApprovalConsumerService
    {
        public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
        {
            var result = await consumer.SubmitAsync(submission, ct);
            if (!loss.Interrupt) return result;
            loss.Interrupt = false;
            throw new TimeoutException("The approval committed before the receipt reached Recruitment.");
        }

        public Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct) => consumer.GetStatusAsync(cycle, ct);
        public Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct) => consumer.CancelAsync(cycle, ct);
    }
}
