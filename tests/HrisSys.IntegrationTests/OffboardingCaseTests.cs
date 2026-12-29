using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Offboarding.Application;
using Offboarding.Domain;
using Offboarding.Infrastructure;
using Offboarding.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class OffboardingCaseTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task CasesUseAuthorizedSourcesSnapshotsAndCompanyScope()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardCaseTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var directory = new Directory();
        var sources = new Sources(directory.ContractEmployee.Id);
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company))
            .AddSingleton<IOffboardingDirectory>(directory)
            .AddSingleton<ISeparationDirectory>(directory)
            .AddSingleton<IOffboardingSourceDirectory>(sources)
            .AddSingleton<TimeProvider>(new Clock(now))
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OffboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<OffboardingCaseService>();
        var templates = scope.ServiceProvider.GetRequiredService<TemplateService>();
        var repository = scope.ServiceProvider.GetRequiredService<IOffboardingRepository>();
        try
        {
            await db.Database.MigrateAsync();
            await new OffboardingSeeder(db).SeedAsync([company, other]);

            var request = new SeparationRequest(company, directory.Employee.Id, true, directory.Today);
            request.Edit(directory.Reason, "Resignation", null, directory.Today.AddDays(10), directory.Today.AddDays(10),
                directory.Employee.StartDate, new(null, null, null, null), Guid.NewGuid(), now.UtcDateTime);
            request.Submit(Guid.NewGuid(), now.UtcDateTime);
            request.Finish(null, SeparationState.Approved, "Approved", now.UtcDateTime);
            request.Confirm(Guid.NewGuid(), "Resignation authority confirmed", now.UtcDateTime);
            var pending = new SeparationRequest(company, directory.PendingEmployee.Id, true, directory.Today);
            pending.Edit(directory.Reason, "Resignation", null, directory.Today.AddDays(10), directory.Today.AddDays(10),
                directory.PendingEmployee.StartDate, new(null, null, null, null), Guid.NewGuid(), now.UtcDateTime);
            db.SeparationRequests.AddRange(request, pending);
            await db.SaveChangesAsync();

            var options = await service.OptionsAsync(default);
            Assert.Equal(directory.Employees.Length, options.Employees.Length);
            Assert.Equal(3, options.Sources.Length);
            Assert.Contains(options.Sources, x => x.Kind == SeparationSource.Request && x.Id == request.Id &&
                x.ReasonId == directory.Reason && x.LastWorkingDay == request.LastWorkingDay);
            Assert.Contains(options.Sources, x => x.Kind == SeparationSource.Contract && x.Id == sources.ContractSource.Id);
            Assert.Contains(options.Sources, x => x.Kind == SeparationSource.DisciplinaryAction);
            var applicable = await service.ApplicableAsync(directory.Employee.Id, directory.Reason, default);
            var suggested = Assert.Single(applicable);
            Assert.True(suggested.Suggested);

            await Assert.ThrowsAsync<ArgumentException>(() => service.InitializeAsync(
                new(directory.PendingEmployee.Id, SeparationSource.Request, pending.Id, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, null), default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InitializeAsync(
                new(directory.PendingEmployee.Id, SeparationSource.Manual, null, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Authority"), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.InitializeAsync(
                new(directory.ManualEmployee.Id, SeparationSource.Manual, null, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, " "), default));
            var manual = await service.InitializeAsync(
                new(directory.ManualEmployee.Id, SeparationSource.Manual, null, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Board resolution 2026-14"), default);
            Assert.Equal("Manual", manual.Source);
            Assert.Null(manual.SourceId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InitializeAsync(
                new(directory.ManualEmployee.Id, SeparationSource.Contract, sources.ContractSource.Id, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Authority"), default));

            await Assert.ThrowsAsync<ArgumentException>(() => service.InitializeAsync(
                new(directory.ContractEmployee.Id, SeparationSource.Contract, sources.ContractSource.Id, directory.Reason,
                    directory.Today.AddDays(20), directory.Today.AddDays(20), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, null), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.InitializeAsync(
                new(directory.ContractEmployee.Id, SeparationSource.Contract, Guid.NewGuid(), directory.Reason,
                    directory.Today.AddDays(20), directory.Today.AddDays(20), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Authority"), default));
            var contract = await service.InitializeAsync(
                new(directory.ContractEmployee.Id, SeparationSource.Contract, sources.ContractSource.Id, directory.Reason,
                    directory.Today.AddDays(20), directory.Today.AddDays(20), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Contract expiry review"), default);
            Assert.Equal("Contract", contract.Source);
            Assert.Equal(sources.ContractSource.Id, contract.SourceId);
            Assert.Equal(4, contract.Tasks.Length);
            Assert.All(contract.Tasks, task => Assert.Equal(contract.EffectiveDate, task.DueDate));
            Assert.All(contract.Tasks.Where(task => task.Responsibility == "Coordinator"),
                task => Assert.Equal(directory.CoordinatorId, task.AssigneeId));
            Assert.All(contract.Tasks.Where(task => task.Responsibility == "Employee"),
                task => Assert.Equal(directory.ContractEmployee.Id, task.AssigneeId));

            var record = await service.InitializeAsync(
                new(directory.Employee.Id, SeparationSource.Request, request.Id, directory.Reason,
                    request.LastWorkingDay, request.EffectiveDate, directory.Today.AddDays(30),
                    directory.CoordinatorId, null, null), default);
            Assert.Equal("Request", record.Source);
            Assert.Equal(request.Id, record.SourceId);
            Assert.Equal(request.LastWorkingDay, record.LastWorkingDay);
            Assert.Equal(request.EffectiveDate, record.EffectiveDate);
            Assert.Equal(1, record.TemplateRevision);
            Assert.True(record.OpenOnboarding);
            Assert.Equal(4, record.Tasks.Length);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InitializeAsync(
                new(directory.Employee.Id, SeparationSource.Request, request.Id, directory.Reason,
                    request.LastWorkingDay, request.EffectiveDate, directory.Today.AddDays(30),
                    directory.CoordinatorId, null, null), default));

            var template = Assert.Single(await templates.ListAsync(default));
            var revised = await templates.SaveAsync(template.Id, new TemplateInput("Updated clearance", "Edited later",
                null, null, null, true, false, template.Tasks.Select(task => new ChecklistItem(task.Name, task.Instructions,
                    task.Responsibility, task.EmployeeId, task.DueOffset, task.Mandatory, task.Verification,
                    task.DocumentTypeId)).ToArray(), template.RowVersion), default);
            Assert.Equal(2, revised.Revision);
            var snapshot = await service.DetailAsync(record.Id, default);
            Assert.Equal("Standard offboarding", snapshot.TemplateName);
            Assert.Equal(1, snapshot.TemplateRevision);
            Assert.Equal(record.Tasks.Select(x => x.Name), snapshot.Tasks.Select(x => x.Name));
            await templates.SaveAsync(null, new TemplateInput("Companywide alternate", null, null, null, null,
                true, false, revised.Tasks, null), default);
            var ambiguous = await service.ApplicableAsync(directory.AmbiguousEmployee.Id, directory.Reason, default);
            Assert.Equal(2, ambiguous.Length);
            Assert.All(ambiguous, item => Assert.False(item.Suggested));
            await Assert.ThrowsAsync<ArgumentException>(() => service.InitializeAsync(
                new(directory.AmbiguousEmployee.Id, SeparationSource.Manual, null, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, null, "Authority"), default));
            var selected = await service.InitializeAsync(
                new(directory.AmbiguousEmployee.Id, SeparationSource.Manual, null, directory.Reason,
                    directory.Today.AddDays(10), directory.Today.AddDays(10), directory.Today.AddDays(30),
                    directory.CoordinatorId, ambiguous[1].Id, "Authority"), default);
            Assert.Equal(ambiguous[1].Name, selected.TemplateName);

            Assert.Empty(await repository.ListAsync(other, null, false, default));
            Assert.Null(await repository.FindAsync(other, record.Id, false, default));
            Assert.Equal(4, (await repository.ListAsync(company, null, false, default)).Length);
            Assert.Equal(4, (await service.DetailAsync(record.Id, default)).Tasks.Length);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Access(Guid company) : IOffboardingAccess
    {
        public OffboardingActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
        public bool Has(string permission, bool write) => true;
    }

    private sealed class Directory : ISeparationDirectory, IOffboardingDirectory
    {
        public Guid Department { get; } = Guid.NewGuid();
        public Guid Position { get; } = Guid.NewGuid();
        public Guid Reason { get; } = Guid.NewGuid();
        public DateOnly Today { get; } = new(2026, 12, 29);
        public Guid CoordinatorId { get; } = Guid.NewGuid();
        public OffboardingEmployment Employee { get; }
        public OffboardingEmployment PendingEmployee { get; }
        public OffboardingEmployment ManualEmployee { get; }
        public OffboardingEmployment ContractEmployee { get; }
        public OffboardingEmployment AmbiguousEmployee { get; }
        public OffboardingEmployment[] Employees { get; }

        public Directory()
        {
            Employee = Make("EMP-1 Employee");
            PendingEmployee = Make("EMP-2 Pending request");
            ManualEmployee = Make("EMP-3 Manual");
            ContractEmployee = Make("EMP-4 Contract");
            AmbiguousEmployee = Make("EMP-6 Ambiguous");
            var coordinator = new OffboardingEmployment(CoordinatorId, "EMP-5 Coordinator", Department, Position, null,
                new DateOnly(2025, 1, 1), true);
            Employees = [Employee, PendingEmployee, ManualEmployee, ContractEmployee, coordinator, AmbiguousEmployee];
        }

        private OffboardingEmployment Make(string name) => new(Guid.NewGuid(), name, Department, Position, null,
            new DateOnly(2025, 1, 1), true);

        public Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Today);
        public Task<OffboardingEmployment[]> EmployeesAsync(Guid companyId, CancellationToken ct) => Task.FromResult(Employees);
        public Task<Choice[]> ReasonsAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new[] { new Choice(Reason, "Resignation") });
        public Task<SourceOptions> SourcesAsync(Guid companyId, Guid employee, bool self, CancellationToken ct) =>
            Task.FromResult(new SourceOptions([], [], []));
        public int NoticeDays(Guid company, Guid reason) => 0;
        public Task ValidateReferencesAsync(Guid company, Guid employee, SeparationReferences references, bool self, CancellationToken ct) =>
            Task.CompletedTask;
        public bool IsVoluntary(Guid reasonId) => reasonId == Reason;
        public Task<TemplateOptions> OptionsAsync(Guid companyId, CancellationToken ct) => Task.FromResult(
            new TemplateOptions([new(Department, "Operations")], [new(Position, "Officer")],
                [new PositionChoice(Position, Department)], Employees.Select(x => new Choice(x.Id, x.Name)).ToArray(),
                [], [new(Reason, "Resignation")]));
    }

    private sealed class Sources(Guid employeeId) : IOffboardingSourceDirectory
    {
        public OffboardingSource ContractSource { get; } = new(SeparationSource.Contract, Guid.NewGuid(), employeeId, "CON-1", null);
        public Task<OffboardingSource[]> DiscoverAsync(Guid company, CancellationToken ct) => Task.FromResult(new[]
        {
            ContractSource,
            new OffboardingSource(SeparationSource.DisciplinaryAction, Guid.NewGuid(), employeeId, "DISC-1", null)
        });
        public Task<bool> HasOpenOnboardingAsync(Guid company, Guid employee, CancellationToken ct) => Task.FromResult(true);
    }
}
