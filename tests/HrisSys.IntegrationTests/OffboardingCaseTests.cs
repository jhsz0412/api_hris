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
        var readiness = new Readiness();
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company))
            .AddSingleton<IOffboardingDirectory>(directory)
            .AddSingleton<ISeparationDirectory>(directory)
            .AddSingleton<IOffboardingSourceDirectory>(sources)
            .AddSingleton<IOffboardingReadiness>(readiness)
            .AddSingleton<IOffboardingExecutionGateway, Gateway>()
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

            var overview = await service.OverviewAsync(default);
            Assert.Equal(0, overview.PendingRequests);
            Assert.Equal(4, overview.ActiveCases);
            Assert.Equal(4, overview.UpcomingSeparations);
            Assert.Equal(16, overview.PendingTasks);
            Assert.Equal(12, overview.ByPeriod.Length);
            Assert.All(overview.ByPeriod, month => Assert.Matches(@"^\d{4}-\d{2}$", month.Label));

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

    [Fact, Trait("Category", "SqlServer")]
    public async Task FinalReviewExecutionAndClosureAreDueIdempotentAndKeepObligations()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardExecutionTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var directory = new Directory();
        var sources = new Sources(directory.ContractEmployee.Id);
        var readiness = new Readiness();
        var gateway = new Gateway
        {
            ContractDrafts = [new(OffboardingObligationKind.Contract, "contract-1", "Resolve contract in Personnel.")]
        };
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company))
            .AddSingleton<IOffboardingDirectory>(directory)
            .AddSingleton<ISeparationDirectory>(directory)
            .AddSingleton<IOffboardingSourceDirectory>(sources)
            .AddSingleton<IOffboardingReadiness>(readiness)
            .AddSingleton<IOffboardingExecutionGateway>(gateway)
            .AddSingleton<TimeProvider>(new Clock(now))
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OffboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<OffboardingCaseService>();
        try
        {
            await db.Database.MigrateAsync();
            await new OffboardingSeeder(db).SeedAsync([company]);
            var item = await service.InitializeAsync(new(directory.ManualEmployee.Id, SeparationSource.Manual, null,
                directory.Reason, directory.Today, directory.Today, directory.Today, directory.CoordinatorId, null,
                "Approved separation authority"), default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReviewAsync(item.Id,
                new("approve", null, item.RowVersion), default));

            foreach (var task in item.Tasks.Where(x => x.Mandatory))
                item = await service.ChangeTaskAsync(item.Id, task.Id,
                    new("complete", "Completed for final review.", null, null, item.RowVersion), default);
            item = await service.ReviewAsync(item.Id, new("approve", "Final clearance reviewed.", item.RowVersion), default);
            Assert.Equal("PendingExecution", item.Status);
            Assert.True(item.ExecutionDue);
            Assert.NotEmpty(item.Obligations);

            item = await service.ExecuteAsync(item.Id, new(item.RowVersion), default);
            Assert.Equal("Executed", item.Status);
            Assert.True(item.ContractsCompleted && item.LeaveCompleted && item.SchedulingCompleted &&
                item.SeparationCompleted && item.AccessCompleted);
            Assert.Equal(1, item.Obligations.Count(x => x.Kind == "Contract"));
            Assert.Equal(1, gateway.SeparationCalls);
            Assert.Equal(1, gateway.AccessCalls);

            var replay = await service.ExecuteAsync(item.Id, new(item.RowVersion), default);
            Assert.Equal("Executed", replay.Status);
            Assert.Equal(1, gateway.SeparationCalls);
            foreach (var obligation in replay.Obligations.Where(x => x.Status == "Open"))
                replay = await service.ChangeObligationAsync(replay.Id, obligation.Id,
                    new("resolve", "Follow-up completed.", obligation.RowVersion), default);
            Assert.Equal(0, replay.OpenObligations);

            replay = await service.ChangeFinalPayAsync(replay.Id,
                new("Completed", "PAY-2026-01", null, replay.RowVersion), default);
            Assert.True(replay.CanClose);
            replay = await service.CloseAsync(replay.Id, new("Closed after follow-up.", replay.RowVersion), default);
            Assert.Equal("Closed", replay.Status);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task ClearanceTasksEnforceSourceReadinessWorkflowAndConcurrency()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardTaskTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var directory = new Directory();
        var sources = new Sources(directory.ContractEmployee.Id);
        var readiness = new Readiness();
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company))
            .AddSingleton<IOffboardingDirectory>(directory)
            .AddSingleton<ISeparationDirectory>(directory)
            .AddSingleton<IOffboardingSourceDirectory>(sources)
            .AddSingleton<IOffboardingReadiness>(readiness)
            .AddSingleton<IOffboardingExecutionGateway, Gateway>()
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
            var baseline = Assert.Single(await templates.ListAsync(default));
            var sourceTemplate = await templates.SaveAsync(baseline.Id, new TemplateInput("Clearance workflow", "Categorized", null, null, null,
                true, true,
                [
                    new ChecklistItem("Return equipment", "Track peripherals", TaskResponsibility.NamedEmployee,
                        directory.Employee.Id, -1, true, TaskVerification.Manual, null, directory.Department,
                        ClearanceCategory.AdministrationProperty),
                    new ChecklistItem("Close contract", null, TaskResponsibility.Coordinator, null, 0, true,
                        TaskVerification.ContractClosed, null, directory.Department, ClearanceCategory.HrDocumentation),
                    new ChecklistItem("Review account", null, TaskResponsibility.Coordinator, null, 0, true,
                        TaskVerification.AccountReview, null, directory.SecondDepartmentId, ClearanceCategory.ItEquipmentAndAccess),
                    new ChecklistItem("Collect document", null, TaskResponsibility.Coordinator, null, 0, false,
                        TaskVerification.DocumentRequirement, directory.DocumentTypeId, directory.Department, ClearanceCategory.HrDocumentation),
                    new ChecklistItem("Review leave", null, TaskResponsibility.Coordinator, null, 0, true,
                        TaskVerification.LeaveReview, null, directory.Department, ClearanceCategory.LeaveAndAttendance),
                    new ChecklistItem("Clear schedule", null, TaskResponsibility.Coordinator, null, 0, false,
                        TaskVerification.SchedulingReview, null, directory.Department, ClearanceCategory.DepartmentTurnover),
                    new ChecklistItem("Acknowledge departure", null, TaskResponsibility.Employee, null, 0, true,
                        TaskVerification.Acknowledgment, null, directory.Department, ClearanceCategory.EmployeeAcknowledgments)
                ], baseline.RowVersion), default);
            Assert.Equal(7, sourceTemplate.Tasks.Length);
            Assert.Equal(ClearanceCategory.ItEquipmentAndAccess, sourceTemplate.Tasks[2].Category);
            Assert.Equal(directory.SecondDepartmentId, sourceTemplate.Tasks[2].ResponsibleDepartmentId);

            var created = await service.InitializeAsync(new(directory.ManualEmployee.Id, SeparationSource.Manual, null,
                directory.Reason, directory.Today, directory.Today, directory.Today.AddDays(10), directory.CoordinatorId,
                sourceTemplate.Id, "Board resolution"), default);
            Assert.Equal(7, created.TotalTasks);
            Assert.Equal(0, created.CompletedTasks);
            Assert.Equal(1, created.OverdueTasks);
            Assert.Equal("AdministrationProperty", created.Tasks[0].Category);
            Assert.Equal("Operations", created.Tasks[0].ResponsibleDepartmentName);
            Assert.Equal("Engineering", created.Tasks[2].ResponsibleDepartmentName);
            Assert.True(created.Tasks[0].Overdue);
            Assert.False(created.Tasks[1].Overdue);

            var manualTask = created.Tasks.Single(x => x.Name == "Return equipment");
            var contractTask = created.Tasks.Single(x => x.Name == "Close contract");
            var accountTask = created.Tasks.Single(x => x.Name == "Review account");
            var ackTask = created.Tasks.Single(x => x.Name == "Acknowledge departure");
            var caseId = created.Id;
            var reassigned = await service.ChangeTaskAsync(caseId, manualTask.Id, new TaskAction("reassign",
                "Handover to employee", directory.Employee.Id, directory.SecondDepartmentId, created.RowVersion), default);
            var moved = reassigned.Tasks.Single(x => x.Id == manualTask.Id);
            Assert.Equal(directory.Employee.Id, moved.AssigneeId);
            Assert.Equal(directory.SecondDepartmentId, moved.ResponsibleDepartmentId);
            Assert.Equal("Engineering", moved.ResponsibleDepartmentName);
            Assert.Contains(reassigned.History, x => x.TaskId == manualTask.Id && x.Action == "reassign" && x.Remarks == "Handover to employee");

            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("reassign", null, Guid.NewGuid(), directory.Department, reassigned.RowVersion), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("reassign", null, directory.Employee.Id, Guid.NewGuid(), reassigned.RowVersion), default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(caseId, ackTask.Id,
                new TaskAction("reassign", null, directory.Employee.Id, directory.Department, reassigned.RowVersion), default));

            var started = await service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("start", null, null, null, reassigned.RowVersion), default);
            Assert.Equal("InProgress", started.Tasks.Single(x => x.Id == manualTask.Id).Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("start", null, null, null, started.RowVersion), default));
            var completed = await service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("complete", "Laptop returned", null, null, started.RowVersion), default);
            var completedTask = completed.Tasks.Single(x => x.Id == manualTask.Id);
            Assert.Equal("Completed", completedTask.Status);
            Assert.Equal("Laptop returned", completedTask.Remarks);
            Assert.NotNull(completedTask.ResolvedAtUtc);
            Assert.Equal(1, completed.CompletedTasks);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(caseId, manualTask.Id,
                new TaskAction("reopen", "stale version", null, null, started.RowVersion), default));

            readiness.Value = new ClearanceReadiness(false, false, false, false, new HashSet<Guid>());
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("complete", null, null, null, completed.RowVersion), default));
            var blocked = await service.DetailAsync(caseId, default);
            Assert.False(blocked.Tasks.Single(x => x.Id == contractTask.Id).SourceReady);
            Assert.False(blocked.Tasks.Single(x => x.Id == accountTask.Id).SourceReady);

            readiness.Value = new ClearanceReadiness(true, true, true, true, new HashSet<Guid> { directory.DocumentTypeId });
            var ready = await service.DetailAsync(caseId, default);
            Assert.All(ready.Tasks.Where(x => x.RequiresSource), x => Assert.True(x.SourceReady));
            var contractDone = await service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("complete", "Contract closed", null, null, ready.RowVersion), default);
            Assert.Equal("Completed", contractDone.Tasks.Single(x => x.Id == contractTask.Id).Status);

            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(caseId, accountTask.Id,
                new TaskAction("waive", " ", null, null, contractDone.RowVersion), default));
            var waived = await service.ChangeTaskAsync(caseId, accountTask.Id,
                new TaskAction("waive", "Shared service account", null, null, contractDone.RowVersion), default);
            Assert.Equal("Waived", waived.Tasks.Single(x => x.Id == accountTask.Id).Status);
            Assert.Equal(1, waived.WaivedTasks);

            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("reopen", "", null, null, waived.RowVersion), default));
            var reopened = await service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("reopen", "Contract correction", null, null, waived.RowVersion), default);
            var reopenedTask = reopened.Tasks.Single(x => x.Id == contractTask.Id);
            Assert.Equal("Pending", reopenedTask.Status);
            Assert.Null(reopenedTask.Remarks);
            Assert.Null(reopenedTask.ResolvedByUserId);
            Assert.Null(reopenedTask.ResolvedAtUtc);
            var contractDoneAgain = await service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("complete", "Reclosed", null, null, reopened.RowVersion), default);
            readiness.Value = new ClearanceReadiness(false, true, true, true, new HashSet<Guid> { directory.DocumentTypeId });
            var degraded = await service.DetailAsync(caseId, default);
            var degradedContract = degraded.Tasks.Single(x => x.Id == contractTask.Id);
            Assert.Equal("Pending", degradedContract.Status);
            Assert.False(degradedContract.SourceReady);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(caseId, ackTask.Id,
                new TaskAction("complete", null, null, null, degraded.RowVersion), default));
            var lostWaived = await service.ChangeTaskAsync(caseId, contractTask.Id,
                new TaskAction("waive", "Contract source no longer verified", null, null, degraded.RowVersion), default);
            Assert.Equal("Waived", lostWaived.Tasks.Single(x => x.Id == contractTask.Id).Status);
            Assert.Contains(lostWaived.History, x => x.TaskId == manualTask.Id && x.Action == "start");
            Assert.Contains(lostWaived.History, x => x.TaskId == manualTask.Id && x.Action == "complete" && x.Remarks == "Laptop returned");
            Assert.Contains(lostWaived.History, x => x.TaskId == contractTask.Id && x.Action == "reopen" && x.Remarks == "Contract correction");
            Assert.Contains(lostWaived.History, x => x.TaskId == accountTask.Id && x.Action == "waive" && x.Remarks == "Shared service account");
            Assert.NotEqual(created.RowVersion, lostWaived.RowVersion);
            Assert.Null(await repository.FindAsync(other, caseId, false, default));
            Assert.Empty(await repository.ListAsync(other, null, true, default));

            var invalidTemplate = await Assert.ThrowsAsync<ArgumentException>(() => templates.SaveAsync(null, new TemplateInput(
                "Bad department reference", null, null, null, null, true, false,
                [new ChecklistItem("Bad task", null, TaskResponsibility.Coordinator, null, 0, true, TaskVerification.Manual, null,
                    Guid.NewGuid(), ClearanceCategory.Other)], null), default));
            Assert.Contains("current company", invalidTemplate.Message);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task ClearanceTasksTrackVerificationAssignmentsWaiversHistoryAndConcurrency()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardTasksTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var directory = new Directory();
        var sources = new Sources(directory.ContractEmployee.Id);
        var readiness = new Readiness();
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(new Access(company))
            .AddSingleton<IOffboardingDirectory>(directory)
            .AddSingleton<ISeparationDirectory>(directory)
            .AddSingleton<IOffboardingSourceDirectory>(sources)
            .AddSingleton<IOffboardingReadiness>(readiness)
            .AddSingleton<IOffboardingExecutionGateway, Gateway>()
            .AddSingleton<TimeProvider>(new Clock(now))
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OffboardingDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<OffboardingCaseService>();
        var templates = scope.ServiceProvider.GetRequiredService<TemplateService>();
        try
        {
            await db.Database.MigrateAsync();
            await new OffboardingSeeder(db).SeedAsync([company]);
            var baseline = Assert.Single(await templates.ListAsync(default));
            ChecklistItem Coordinator(string name, TaskVerification verification, int dueOffset, bool mandatory,
                Guid? department = null, ClearanceCategory category = ClearanceCategory.Other, Guid? documentType = null) =>
                new(name, null, TaskResponsibility.Coordinator, null, dueOffset, mandatory, verification,
                    documentType, department, category);
            var tasks = new[]
            {
                Coordinator("IT handover", TaskVerification.Manual, 0, true, directory.Department, ClearanceCategory.ItEquipmentAndAccess),
                Coordinator("Contract closure", TaskVerification.ContractClosed, 0, true, null, ClearanceCategory.HrDocumentation),
                Coordinator("Identity account review", TaskVerification.AccountReview, 5, false, directory.Department, ClearanceCategory.ItEquipmentAndAccess),
                Coordinator("Employee file requirements", TaskVerification.DocumentRequirement, 0, true, null, ClearanceCategory.HrDocumentation, directory.DocumentTypeId),
                Coordinator("Leave reconciliation", TaskVerification.LeaveReview, 0, false, null, ClearanceCategory.LeaveAndAttendance),
                Coordinator("Schedule reconciliation", TaskVerification.SchedulingReview, 0, false, null, ClearanceCategory.LeaveAndAttendance),
                new ChecklistItem("Acknowledge departure instructions", null, TaskResponsibility.Employee, null, 0, false,
                    TaskVerification.Acknowledgment, null, null, ClearanceCategory.EmployeeAcknowledgments),
                Coordinator("Return company property", TaskVerification.Manual, -1, true, directory.Department, ClearanceCategory.AdministrationProperty)
            };
            await templates.SaveAsync(baseline.Id, new TemplateInput(baseline.Name, baseline.Description, null, null, null,
                true, true, tasks, baseline.RowVersion), default);
            var created = await service.InitializeAsync(new(directory.ManualEmployee.Id, SeparationSource.Manual, null,
                directory.Reason, directory.Today, directory.Today, directory.Today.AddDays(30), directory.CoordinatorId,
                baseline.Id, "Board resolution 2026-14"), default);
            Assert.Equal(8, created.TotalTasks);
            Assert.Equal(0, created.CompletedTasks);
            Assert.Equal(1, created.OverdueTasks);
            Assert.Equal(8, created.Tasks.Length);
            var itTask = created.Tasks.Single(x => x.Name == "IT handover");
            Assert.Equal("ItEquipmentAndAccess", itTask.Category);
            Assert.Equal(directory.Department, itTask.ResponsibleDepartmentId);
            Assert.Equal("Operations", itTask.ResponsibleDepartmentName);
            Assert.Equal(directory.CoordinatorId, itTask.AssigneeId);
            Assert.False(itTask.Overdue);
            var propertyTask = created.Tasks.Single(x => x.Name == "Return company property");
            Assert.True(propertyTask.Overdue);
            var acknowledgment = created.Tasks.Single(x => x.Name == "Acknowledge departure instructions");
            Assert.Equal("EmployeeAcknowledgments", acknowledgment.Category);
            Assert.Equal(directory.ManualEmployee.Id, acknowledgment.AssigneeId);
            Assert.Equal("Acknowledgment", acknowledgment.Verification);
            var listed = (await service.ListAsync(null, default)).Single(x => x.Id == created.Id);
            Assert.Equal(8, listed.TotalTasks);
            Assert.Equal(1, listed.OverdueTasks);
            Assert.Empty(listed.Tasks);

            var view = created;
            var version = view.RowVersion.ToArray();
            view = await service.ChangeTaskAsync(view.Id, itTask.Id,
                new("start", null, null, null, view.RowVersion), default);
            Assert.Equal("InProgress", view.Tasks.Single(x => x.Id == itTask.Id).Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, itTask.Id,
                new("start", null, null, null, version), default));
            view = await service.ChangeTaskAsync(view.Id, itTask.Id,
                new("complete", "Handover complete", null, null, view.RowVersion), default);
            var completedIt = view.Tasks.Single(x => x.Id == itTask.Id);
            Assert.Equal("Completed", completedIt.Status);
            Assert.Equal("Handover complete", completedIt.Remarks);
            Assert.NotNull(completedIt.ResolvedAtUtc);
            Assert.Equal(1, view.CompletedTasks);
            Assert.Contains(view.History, x => x.TaskId == itTask.Id && x.Action == "complete" && x.Remarks == "Handover complete");
            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(view.Id, itTask.Id,
                new("reopen", " ", null, null, view.RowVersion), default));
            view = await service.ChangeTaskAsync(view.Id, itTask.Id,
                new("reopen", "Reopen for correction", null, null, view.RowVersion), default);
            var reopened = view.Tasks.Single(x => x.Id == itTask.Id);
            Assert.Equal("Pending", reopened.Status);
            Assert.Null(reopened.Remarks);
            Assert.Null(reopened.ResolvedAtUtc);
            Assert.Equal(0, view.CompletedTasks);
            Assert.Contains(view.History, x => x.Action == "reopen" && x.Remarks == "Reopen for correction");

            var contractTask = view.Tasks.Single(x => x.Name == "Contract closure");
            readiness.Value = readiness.Value with { ContractClosed = false };
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, contractTask.Id,
                new("complete", null, null, null, view.RowVersion), default));
            Assert.False((await service.DetailAsync(view.Id, default)).Tasks.Single(x => x.Id == contractTask.Id).SourceReady);
            readiness.Value = readiness.Value with { ContractClosed = true };
            Assert.True((await service.DetailAsync(view.Id, default)).Tasks.Single(x => x.Id == contractTask.Id).SourceReady);
            view = await service.ChangeTaskAsync(view.Id, contractTask.Id,
                new("complete", "Contract terminated", null, null, view.RowVersion), default);
            Assert.Equal("Completed", view.Tasks.Single(x => x.Id == contractTask.Id).Status);

            var leaveTask = view.Tasks.Single(x => x.Name == "Leave reconciliation");
            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(view.Id, leaveTask.Id,
                new("waive", " ", null, null, view.RowVersion), default));
            readiness.Value = readiness.Value with { LeaveReviewed = false };
            view = await service.ChangeTaskAsync(view.Id, leaveTask.Id,
                new("waive", "No open leave obligations", null, null, view.RowVersion), default);
            Assert.Equal("Waived", view.Tasks.Single(x => x.Id == leaveTask.Id).Status);
            Assert.Equal(1, view.WaivedTasks);
            Assert.Contains(view.History, x => x.TaskId == leaveTask.Id && x.Action == "waive" &&
                x.Remarks == "No open leave obligations");

            var accountTask = view.Tasks.Single(x => x.Name == "Identity account review");
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, accountTask.Id,
                new("complete", null, null, null, view.RowVersion), default));
            readiness.Value = readiness.Value with { AccountInactive = true };
            view = await service.ChangeTaskAsync(view.Id, accountTask.Id,
                new("complete", "Account disabled", null, null, view.RowVersion), default);
            Assert.Equal("Completed", view.Tasks.Single(x => x.Id == accountTask.Id).Status);

            var scheduleTask = view.Tasks.Single(x => x.Name == "Schedule reconciliation");
            readiness.Value = readiness.Value with { ScheduleReviewed = true };
            view = await service.ChangeTaskAsync(view.Id, scheduleTask.Id,
                new("complete", "No future published shifts", null, null, view.RowVersion), default);
            Assert.Equal("Completed", view.Tasks.Single(x => x.Id == scheduleTask.Id).Status);

            var documentTask = view.Tasks.Single(x => x.Name == "Employee file requirements");
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, documentTask.Id,
                new("complete", null, null, null, view.RowVersion), default));
            readiness.Value = readiness.Value with { Documents = new HashSet<Guid> { directory.DocumentTypeId } };
            view = await service.ChangeTaskAsync(view.Id, documentTask.Id,
                new("complete", "Exit document verified", null, null, view.RowVersion), default);
            Assert.Equal("Completed", view.Tasks.Single(x => x.Id == documentTask.Id).Status);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, acknowledgment.Id,
                new("complete", null, null, null, view.RowVersion), default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeTaskAsync(view.Id, acknowledgment.Id,
                new("reassign", null, directory.Employee.Id, null, view.RowVersion), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(view.Id, itTask.Id,
                new("reassign", null, Guid.NewGuid(), null, view.RowVersion), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeTaskAsync(view.Id, itTask.Id,
                new("reassign", null, directory.Employee.Id, Guid.NewGuid(), view.RowVersion), default));
            view = await service.ChangeTaskAsync(view.Id, itTask.Id,
                new("reassign", "Transferred to employee", directory.Employee.Id, null, view.RowVersion), default);
            var reassigned = view.Tasks.Single(x => x.Id == itTask.Id);
            Assert.Equal(directory.Employee.Id, reassigned.AssigneeId);
            Assert.Equal("EMP-1 Employee", reassigned.AssigneeName);
            Assert.Null(reassigned.ResponsibleDepartmentId);
            Assert.Null(reassigned.ResponsibleDepartmentName);

            view = await service.ChangeTaskAsync(view.Id, propertyTask.Id,
                new("complete", "Property returned", null, null, view.RowVersion), default);
            Assert.Equal("Completed", view.Tasks.Single(x => x.Id == propertyTask.Id).Status);
            Assert.Equal(0, view.OverdueTasks);
            Assert.Equal(5, view.CompletedTasks);
            Assert.Equal(1, view.WaivedTasks);
            Assert.True(view.History.Length >= 10);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ChangeTaskAsync(Guid.NewGuid(), itTask.Id,
                new("start", null, null, null, view.RowVersion), default));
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

    private sealed class Readiness : IOffboardingReadiness
    {
        public bool ContractClosed { get; set; }
        public bool AccountInactive { get; set; }
        public bool LeaveReviewed { get; set; }
        public bool ScheduleReviewed { get; set; }
        public HashSet<Guid> Documents { get; } = [];

        public ClearanceReadiness Value
        {
            get => new(ContractClosed, AccountInactive, LeaveReviewed, ScheduleReviewed, Documents);
            set
            {
                ContractClosed = value.ContractClosed;
                AccountInactive = value.AccountInactive;
                LeaveReviewed = value.LeaveReviewed;
                ScheduleReviewed = value.ScheduleReviewed;
                Documents.Clear();
                foreach (var id in value.Documents) Documents.Add(id);
            }
        }

        public Task<ClearanceReadiness> CheckAsync(OffboardingCase item, CancellationToken ct) => Task.FromResult(Value);
    }

    private sealed class Gateway : IOffboardingExecutionGateway
    {
        public OffboardingObligationDraft[] ContractDrafts { get; init; } = [];
        public int SeparationCalls { get; private set; }
        public int AccessCalls { get; private set; }
        public Task<OffboardingObligationDraft[]> ReconcileContractsAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(ContractDrafts);
        public Task<OffboardingObligationDraft[]> ReconcileLeaveAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OffboardingObligationDraft>());
        public Task<OffboardingObligationDraft[]> ReconcileSchedulingAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OffboardingObligationDraft>());
        public Task SeparateAsync(OffboardingCase item, string reference, CancellationToken ct) { SeparationCalls++; return Task.CompletedTask; }
        public Task RevokeAccessAsync(OffboardingCase item, string reference, CancellationToken ct) { AccessCalls++; return Task.CompletedTask; }
    }

    private sealed class Access(Guid company) : IOffboardingAccess
    {
        public OffboardingActor Require(string permission, bool write) => new(company, Guid.NewGuid(), null);
        public bool Has(string permission, bool write) => true;
    }

    private sealed class Directory : ISeparationDirectory, IOffboardingDirectory
    {
        public Guid Department { get; } = Guid.NewGuid();
        public Guid SecondDepartmentId { get; } = Guid.NewGuid();
        public Guid DocumentTypeId { get; } = Guid.NewGuid();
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
            new TemplateOptions([new(Department, "Operations"), new(SecondDepartmentId, "Engineering")],
                [new(Position, "Officer")], [new PositionChoice(Position, Department)],
                Employees.Select(x => new Choice(x.Id, x.Name)).ToArray(),
                [new(DocumentTypeId, "Signed exit document")], [new(Reason, "Resignation")]));
        public Task<Choice[]> DepartmentsAsync(Guid companyId, CancellationToken ct) =>
            Task.FromResult(new[] { new Choice(Department, "Operations"), new Choice(SecondDepartmentId, "Engineering") });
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
