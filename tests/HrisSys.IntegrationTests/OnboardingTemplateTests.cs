using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Onboarding.Application;
using Onboarding.Domain;
using Onboarding.Infrastructure;
using Onboarding.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class OnboardingTemplateTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task SeedPreservesEditsAndTemplatesRejectForeignReferencesAndStaleVersions()
    {
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OnboardTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var source = new Sources();
        var readiness = new Readiness();
        var access = new Access(company) { EmployeeId = source.Hire.EmployeeId };
        await using var provider = new ServiceCollection().AddOnboarding(config)
            .AddSingleton<IOnboardingSources>(source)
            .AddSingleton<IOnboardingReadiness>(readiness).AddSingleton(TimeProvider.System)
            .AddSingleton<IOnboardingAccess>(access).AddSingleton<IOnboardingDirectory, Directory>().BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<TemplateService>();
        try
        {
            await db.Database.MigrateAsync();
            var seeder = new OnboardingSeeder(db);
            await seeder.SeedAsync([company, other]);
            var original = Assert.Single(await service.ListAsync(default));
            var input = new TemplateInput("Company checklist", null, null, null, true, true,
                original.Tasks.Reverse().ToArray(), original.RowVersion);
            var updated = await service.SaveAsync(original.Id, input, default);
            Assert.Equal(2, updated.Revision);
            Assert.Equal(original.Tasks.Last(), updated.Tasks.First());
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(original.Id, input, default));
            var foreign = await db.Templates.SingleAsync(x => x.CompanyId == other);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(foreign.Id, input, default));
            await seeder.SeedAsync([company, other]);
            Assert.Equal("Company checklist", Assert.Single(await service.ListAsync(default)).Name);
            var onboarding = scope.ServiceProvider.GetRequiredService<EmployeeOnboardingService>();
            Assert.Single((await onboarding.OptionsAsync(default)).Hires);
            await Assert.ThrowsAsync<ArgumentException>(() => onboarding.InitializeAsync(
                new(source.Hire.EmployeeId, null, null, source.Direct.Id, source.Direct.StartDate), default));
            var record = await onboarding.InitializeAsync(
                new(source.Hire.EmployeeId, source.Hire.OfferId, null, source.Direct.Id, source.Direct.StartDate), default);
            Assert.Equal(updated.Revision, record.TemplateRevision);
            Assert.Equal(updated.Tasks[0].Name, record.Tasks[0].Name);
            Assert.Equal(record.StartDate.AddDays(updated.Tasks[0].DueOffset), record.Tasks[0].DueDate);
            Assert.Equal("NotStarted", record.Status);
            Assert.Empty((await onboarding.OptionsAsync(default)).Hires);
            await Assert.ThrowsAsync<InvalidOperationException>(() => onboarding.InitializeAsync(
                new(source.Hire.EmployeeId, source.Hire.OfferId, null, source.Direct.Id, source.Direct.StartDate), default));
            var direct = await onboarding.InitializeAsync(
                new(source.Direct.Id, null, null, source.Direct.Id, source.Direct.StartDate), default);
            Assert.Null(direct.OfferId);
            var contract = Assert.Single(record.Tasks, x => x.Verification == "Contract");
            await Assert.ThrowsAsync<InvalidOperationException>(() => onboarding.ChangeTaskAsync(record.Id, contract.Id,
                new("complete", null, null, record.RowVersion), default));
            await Assert.ThrowsAsync<ArgumentException>(() => onboarding.ChangeTaskAsync(record.Id, contract.Id,
                new("waive", null, null, record.RowVersion), default));
            var waived = await onboarding.ChangeTaskAsync(record.Id, contract.Id,
                new("waive", "Approved company exemption", null, record.RowVersion), default);
            Assert.Equal("InProgress", waived.Status);
            Assert.Equal("Waived", Assert.Single(waived.Tasks, x => x.Id == contract.Id).Status);
            Assert.Equal("waive", Assert.Single(waived.History).Action);
            var manual = Assert.Single(waived.Tasks, x => x.Name == "Prepare workplace and equipment");
            await Assert.ThrowsAsync<InvalidOperationException>(() => onboarding.ChangeTaskAsync(record.Id, manual.Id,
                new("start", null, null, record.RowVersion), default));
            var complete = await onboarding.ChangeTaskAsync(record.Id, manual.Id,
                new("complete", "Equipment checked", null, waived.RowVersion), default);
            Assert.Equal("Completed", Assert.Single(complete.Tasks, x => x.Id == manual.Id).Status);
            var my = Assert.Single(await onboarding.MineAsync(default));
            Assert.Equal(record.Id, my.Id);
            Assert.Null(my.OfferId);
            Assert.Empty(my.History);
            var orientation = Assert.Single(my.Tasks);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => onboarding.ChangeMyTaskAsync(direct.Id, orientation.Id,
                new("complete", "", null, direct.RowVersion), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => onboarding.ChangeMyTaskAsync(record.Id, manual.Id,
                new("complete", "", null, my.RowVersion), default));
            var myResult = await onboarding.ChangeMyTaskAsync(record.Id, orientation.Id,
                new("complete", "Attended", null, my.RowVersion), default);
            Assert.Equal("Completed", Assert.Single(myResult.Tasks).Status);
            var overview = await onboarding.OverviewAsync(default);
            Assert.Equal(2, overview.Active);
            Assert.Equal(0, overview.Awaiting);
            Assert.True(overview.PendingTasks > 0);
            var directContract = Assert.Single(direct.Tasks, x => x.Verification == "Contract");
            readiness.ContractReady = true;
            var verified = await onboarding.ChangeTaskAsync(direct.Id, directContract.Id,
                new("complete", null, null, direct.RowVersion), default);
            Assert.Equal("Completed", Assert.Single(verified.Tasks, x => x.Id == directContract.Id).Status);
            readiness.ContractReady = false;
            var required = await Assert.ThrowsAsync<InvalidOperationException>(() => onboarding.TransitionAsync(direct.Id,
                new("complete", null, verified.RowVersion), default));
            Assert.Contains(directContract.Name, required.Message);
            var staleSource = await onboarding.DetailAsync(direct.Id, default);
            Assert.Equal("Pending", Assert.Single(staleSource.Tasks, x => x.Id == directContract.Id).Status);
            var finished = await onboarding.TransitionAsync(record.Id,
                new("complete", "All required items resolved", myResult.RowVersion), default);
            Assert.Equal("Completed", finished.Status);
            Assert.NotNull(finished.CompletedAtUtc);
            Assert.NotNull(finished.CompletedByUserId);
            Assert.Contains(finished.History, x => x.Action == "completed");
            await Assert.ThrowsAsync<ArgumentException>(() => onboarding.TransitionAsync(record.Id,
                new("reopen", null, finished.RowVersion), default));
            var reopened = await onboarding.TransitionAsync(record.Id,
                new("reopen", "Review onboarding checklist again", finished.RowVersion), default);
            Assert.Equal("InProgress", reopened.Status);
            Assert.Contains(reopened.History, x => x.Action == "completed");
            Assert.Contains(reopened.History, x => x.Action == "reopened");
            await service.SaveAsync(original.Id, input with { Name = "Edited after assignment", RowVersion = updated.RowVersion }, default);
            Assert.Equal("Company checklist", (await onboarding.DetailAsync(record.Id, default)).TemplateName);
            Assert.Equal(2, await db.Templates.CountAsync());
            Assert.True(await db.AuditLogs.AnyAsync(x => x.CompanyId == company && x.Action == "Modified"));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null,
                input with { IsDefault = false, DepartmentId = Guid.NewGuid() }, default));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Sources : IOnboardingSources
    {
        public OnboardingEmployment Direct { get; } = new(Guid.NewGuid(), "Direct hire", Guid.NewGuid(), Guid.NewGuid(),
            null, new DateOnly(2026, 12, 1), true);
        public HiringSource Hire { get; } = new(Guid.NewGuid(), Guid.NewGuid(), "OFR-01");
        public Task<OnboardingEmployment[]> EmployeesAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult<OnboardingEmployment[]>([Direct, Direct with { Id = Hire.EmployeeId, Name = "Recruitment hire" }]);
        public Task<HiringSource[]> HiresAsync(Guid companyId, CancellationToken ct) => Task.FromResult<HiringSource[]>([Hire]);
        public Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Direct.StartDate);
    }

    private sealed class Readiness : IOnboardingReadiness
    {
        public bool ContractReady { get; set; }
        public Task<SourceReadiness> CheckAsync(OnboardingRecord record, CancellationToken ct) =>
            Task.FromResult(SourceReadiness.Empty with { Contract = ContractReady });
    }

    private sealed class Access(Guid company) : IOnboardingAccess
    {
        public Guid? EmployeeId { get; init; }
        public OnboardingActor Require(string permission, bool write) => new(company, Guid.NewGuid(), EmployeeId);
        public bool Has(string permission, bool write) => true;
    }

    private sealed class Directory : IOnboardingDirectory
    {
        public Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct) => Task.FromResult(
            new TemplateOptions([], [], [], [], []));
    }
}
