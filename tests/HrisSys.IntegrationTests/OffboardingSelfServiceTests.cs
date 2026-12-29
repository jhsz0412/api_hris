using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Offboarding.Application;
using Offboarding.Domain;
using Offboarding.Infrastructure;
using Offboarding.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class OffboardingSelfServiceTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task SelfServiceTasksAndExitInterviewRespectOwnershipPermissionsAndHistory()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_OffboardSelfTest_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:HrisSys"] = connection
        }).Build();
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var directory = new Directory();
        var sources = new Sources();
        var readiness = new Readiness();
        var access = new Access(company);
        var now = new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero);
        await using var provider = new ServiceCollection().AddOffboarding(config)
            .AddSingleton<IOffboardingAccess>(access)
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
            await new OffboardingSeeder(db).SeedAsync([company, other]);
            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.TemplatesRead, OffboardingPermissions.TemplatesManage]);
            var baseline = Assert.Single(await templates.ListAsync(default));
            var taskTemplate = await templates.SaveAsync(baseline.Id, new TemplateInput("Self service clearance", null, null, null, null,
                true, true,
                [
                    new ChecklistItem("Return laptop", "Bring your laptop", TaskResponsibility.Employee, null, 0, true,
                        TaskVerification.Manual, null, directory.Department, ClearanceCategory.AdministrationProperty),
                    new ChecklistItem("Acknowledge departure", null, TaskResponsibility.Employee, null, 0, true,
                        TaskVerification.Acknowledgment, null, directory.Department, ClearanceCategory.EmployeeAcknowledgments),
                    new ChecklistItem("Upload signed exit form", null, TaskResponsibility.Employee, null, 0, false,
                        TaskVerification.DocumentRequirement, directory.DocumentTypeId, directory.Department, ClearanceCategory.HrDocumentation),
                    new ChecklistItem("Coordinate IT review", null, TaskResponsibility.Coordinator, null, 0, false,
                        TaskVerification.Manual, null, directory.Department, ClearanceCategory.ItEquipmentAndAccess)
                ], baseline.RowVersion), default);

            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.Read, OffboardingPermissions.Manage]);
            var created = await service.InitializeAsync(new(directory.ManualEmployee.Id, SeparationSource.Manual, null,
                directory.Reason, directory.Today, directory.Today, directory.Today.AddDays(10), directory.CoordinatorId,
                taskTemplate.Id, "Board resolution 2026-15"), default);
            Assert.Equal(4, created.Tasks.Length);
            Assert.Null(created.ExitInterview);
            var manualTask = created.Tasks.Single(x => x.Name == "Return laptop");
            var ackTask = created.Tasks.Single(x => x.Name == "Acknowledge departure");
            var documentTask = created.Tasks.Single(x => x.Name == "Upload signed exit form");
            var coordinatorTask = created.Tasks.Single(x => x.Name == "Coordinate IT review");

            access.SetEmployee(directory.ManualEmployee.Id, directory.ManualEmployeeUser);
            var mine = Assert.Single(await service.MineAsync(default));
            Assert.Equal(3, mine.Tasks.Length);
            Assert.DoesNotContain(mine.Tasks, x => x.Id == coordinatorTask.Id);
            Assert.All(mine.Tasks, x => Assert.Equal(directory.ManualEmployee.Id, x.AssigneeId));
            Assert.Null(mine.ExitInterview);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeMyTaskAsync(created.Id, coordinatorTask.Id,
                new("start", null, null, null, mine.RowVersion), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeMyTaskAsync(created.Id, documentTask.Id,
                new("complete", null, null, null, mine.RowVersion), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeMyTaskAsync(created.Id, ackTask.Id,
                new("start", null, null, null, mine.RowVersion), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeMyTaskAsync(created.Id, ackTask.Id,
                new("complete", null, null, null, mine.RowVersion), default));

            var started = await service.ChangeMyTaskAsync(created.Id, manualTask.Id,
                new("start", null, null, null, mine.RowVersion), default);
            Assert.Equal("InProgress", started.Tasks.Single(x => x.Id == manualTask.Id).Status);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeMyTaskAsync(created.Id, manualTask.Id,
                new("complete", null, null, null, mine.RowVersion), default));
            var completed = await service.ChangeMyTaskAsync(created.Id, manualTask.Id,
                new("complete", "Laptop returned to IT", null, null, started.RowVersion), default);
            Assert.Equal("Completed", completed.Tasks.Single(x => x.Id == manualTask.Id).Status);
            Assert.Equal("Laptop returned to IT", completed.Tasks.Single(x => x.Id == manualTask.Id).Remarks);
            Assert.Contains(completed.History, x => x.TaskId == manualTask.Id && x.Action == "complete");

            var acknowledged = await service.ChangeMyTaskAsync(created.Id, ackTask.Id,
                new("acknowledge", "I understand the departure instructions", null, null, completed.RowVersion), default);
            Assert.Equal("Completed", acknowledged.Tasks.Single(x => x.Id == ackTask.Id).Status);
            Assert.Contains(acknowledged.History, x => x.TaskId == ackTask.Id && x.Action == "acknowledge");

            readiness.Value = readiness.Value with { Documents = new HashSet<Guid> { directory.DocumentTypeId } };
            var afterReadiness = Assert.Single(await service.MineAsync(default));
            Assert.True(afterReadiness.Tasks.Single(x => x.Id == documentTask.Id).SourceReady);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeMyTaskAsync(created.Id, documentTask.Id,
                new("complete", null, null, null, afterReadiness.RowVersion), default));

            access.SetEmployee(directory.OtherEmployee.Id, directory.OtherEmployeeUser);
            Assert.Empty(await service.MineAsync(default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ChangeMyTaskAsync(created.Id, manualTask.Id,
                new("start", null, null, null, afterReadiness.RowVersion), default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("draft", "Not mine"), default));
            access.Company = other;
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("draft", "Other company"), default));

            access.Company = company;
            access.SetEmployee(directory.ManualEmployee.Id, directory.ManualEmployeeUser);
            var draft = await service.SaveMyExitInterviewAsync(created.Id, ExitInput("draft", null), default);
            var draftInterview = Assert.IsType<ExitInterviewView>(draft.ExitInterview);
            Assert.Equal("Draft", draftInterview.Status);
            Assert.Null(draftInterview.HrNotes);
            Assert.False(draftInterview.HasHrNotes);
            Assert.Null(draftInterview.SubmittedByUserId);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("submit", "Great colleagues", new byte[0]), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("submit", null, draftInterview.RowVersion), default));
            var invalidRating = ExitInput("submit", "Great colleagues", draftInterview.RowVersion) with { OverallRating = 6 };
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveMyExitInterviewAsync(created.Id, invalidRating, default));
            var submitted = await service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("submit", "Great colleagues", draftInterview.RowVersion), default);
            var submittedInterview = Assert.IsType<ExitInterviewView>(submitted.ExitInterview);
            Assert.Equal("Submitted", submittedInterview.Status);
            Assert.Equal(directory.ManualEmployeeUser, submittedInterview.SubmittedByUserId);
            Assert.NotNull(submittedInterview.SubmittedAtUtc);
            Assert.Equal(4, submittedInterview.OverallRating);
            Assert.Equal("Resignation", submittedInterview.Reason);

            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("review", "not allowed", submittedInterview.RowVersion), default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("draft", "cannot revert", submittedInterview.RowVersion), default));
            var resubmitted = await service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("submit", "Even better colleagues", submittedInterview.RowVersion), default);
            Assert.Equal("Submitted", resubmitted.ExitInterview!.Status);
            Assert.Contains("Even better", resubmitted.ExitInterview.WhatWentWell);

            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.Read, OffboardingPermissions.Manage]);
            var hrView = await service.DetailAsync(created.Id, default);
            Assert.NotNull(hrView.ExitInterview);
            Assert.Null(hrView.ExitInterview.HrNotes);
            Assert.False(hrView.ExitInterview.HasHrNotes);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveExitInterviewAsync(created.Id,
                ExitInput("record", "HR update", resubmitted.ExitInterview.RowVersion) with { HrNotes = "Restricted note" }, default));
            var recorded = await service.SaveExitInterviewAsync(created.Id,
                ExitInput("record", "HR update", resubmitted.ExitInterview.RowVersion), default);
            Assert.Equal("Submitted", recorded.ExitInterview!.Status);
            Assert.Equal(directory.ManualEmployeeUser, recorded.ExitInterview.SubmittedByUserId);
            Assert.Null(recorded.ExitInterview.HrNotes);

            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.Read, OffboardingPermissions.Manage,
                OffboardingPermissions.Confidential]);
            var withNotes = await service.SaveExitInterviewAsync(created.Id,
                ExitInput("record", "HR update with notes", recorded.ExitInterview.RowVersion) with
                {
                    HrNotes = "Restricted: follow up on workload concerns"
                }, default);
            Assert.Equal("Restricted: follow up on workload concerns", withNotes.ExitInterview!.HrNotes);
            Assert.True(withNotes.ExitInterview.HasHrNotes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(created.Id,
                ExitInput("review", null, resubmitted.ExitInterview.RowVersion), default));
            var reviewed = await service.SaveExitInterviewAsync(created.Id,
                ExitInput("review", null, withNotes.ExitInterview.RowVersion), default);
            Assert.Equal("Reviewed", reviewed.ExitInterview!.Status);
            Assert.Equal(directory.CoordinatorId, reviewed.ExitInterview.ReviewedByUserId);
            Assert.NotNull(reviewed.ExitInterview.ReviewedAtUtc);
            Assert.Equal("Restricted: follow up on workload concerns", reviewed.ExitInterview.HrNotes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(created.Id,
                ExitInput("close", null, withNotes.ExitInterview.RowVersion), default));

            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.Read, OffboardingPermissions.Manage]);
            var masked = await service.DetailAsync(created.Id, default);
            Assert.Null(masked.ExitInterview!.HrNotes);
            Assert.True(masked.ExitInterview.HasHrNotes);
            Assert.Equal(2, masked.CompletedTasks);
            Assert.Equal("Completed", masked.Tasks.Single(x => x.Id == ackTask.Id).Status);

            access.SetEmployee(directory.ManualEmployee.Id, directory.ManualEmployeeUser);
            var employeeView = Assert.Single(await service.MineAsync(default));
            Assert.Equal("Reviewed", employeeView.ExitInterview!.Status);
            Assert.Null(employeeView.ExitInterview.HrNotes);
            Assert.False(employeeView.ExitInterview.HasHrNotes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveMyExitInterviewAsync(created.Id,
                ExitInput("submit", "late edit", employeeView.ExitInterview.RowVersion), default));

            access.SetHr(directory.CoordinatorId, [OffboardingPermissions.Read, OffboardingPermissions.Manage,
                OffboardingPermissions.Confidential]);
            var closed = await service.SaveExitInterviewAsync(created.Id,
                ExitInput("close", null, reviewed.ExitInterview.RowVersion), default);
            Assert.Equal("Closed", closed.ExitInterview!.Status);
            Assert.Equal(directory.CoordinatorId, closed.ExitInterview.ClosedByUserId);
            Assert.Equal("Restricted: follow up on workload concerns", closed.ExitInterview.HrNotes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(created.Id,
                ExitInput("close", null, closed.ExitInterview.RowVersion), default));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(created.Id,
                ExitInput("record", "locked", closed.ExitInterview.RowVersion), default));
            Assert.Equal(2, closed.CompletedTasks);
            Assert.Contains(closed.History, x => x.TaskId == manualTask.Id && x.Action == "complete");
            Assert.Contains(closed.History, x => x.TaskId == ackTask.Id && x.Action == "acknowledge");
            Assert.Equal(1, await db.ExitInterviews.CountAsync(x => x.CompanyId == company && x.CaseId == created.Id));
            Assert.Equal(0, await db.ExitInterviews.CountAsync(x => x.CompanyId == other));

            var hrCase = await service.InitializeAsync(new(directory.OtherEmployee.Id, SeparationSource.Manual, null,
                directory.Reason, directory.Today, directory.Today, directory.Today.AddDays(10), directory.CoordinatorId,
                taskTemplate.Id, "Board resolution 2026-16"), default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(hrCase.Id,
                ExitInput("review", null, null), default));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveExitInterviewAsync(hrCase.Id,
                new ExitInterviewInput("record", directory.Today, "HR Interviewer", "Resignation", null, null, null,
                    null, null, null, "No structured feedback", "Restricted HR note", null), default));
            var hrRecorded = await service.SaveExitInterviewAsync(hrCase.Id,
                new ExitInterviewInput("record", directory.Today, "HR Interviewer", "Resignation", "Good team", "Clearer goals",
                    "Keep the garden", 4, 3, 5, "Employee found the role valuable", "Restricted HR note", null), default);
            Assert.Equal("Submitted", hrRecorded.ExitInterview!.Status);
            Assert.Equal(directory.CoordinatorId, hrRecorded.ExitInterview.SubmittedByUserId);
            Assert.Equal("Restricted HR note", hrRecorded.ExitInterview.HrNotes);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveExitInterviewAsync(hrCase.Id,
                ExitInput("close", null, hrRecorded.ExitInterview.RowVersion), default));
            var hrReviewed = await service.SaveExitInterviewAsync(hrCase.Id,
                ExitInput("review", null, hrRecorded.ExitInterview.RowVersion), default);
            var hrClosed = await service.SaveExitInterviewAsync(hrCase.Id,
                ExitInput("close", null, hrReviewed.ExitInterview!.RowVersion), default);
            Assert.Equal("Closed", hrClosed.ExitInterview!.Status);
            Assert.Equal("Good team", hrClosed.ExitInterview.WhatWentWell);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static ExitInterviewInput ExitInput(string action, string? wentWell, byte[]? rowVersion = null) => new(
        action, new DateOnly(2026, 12, 29), "HR Interviewer", "Resignation", wentWell,
        wentWell is null ? null : "More clarity", wentWell is null ? null : "More recognition",
        4, 3, 5, "Additional comments", null, rowVersion);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Readiness : IOffboardingReadiness
    {
        public ClearanceReadiness Value { get; set; } = ClearanceReadiness.Empty;
        public Task<ClearanceReadiness> CheckAsync(OffboardingCase item, CancellationToken ct) => Task.FromResult(Value);
    }

    private sealed class Gateway : IOffboardingExecutionGateway
    {
        public Task<OffboardingObligationDraft[]> ReconcileContractsAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OffboardingObligationDraft>());
        public Task<OffboardingObligationDraft[]> ReconcileLeaveAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OffboardingObligationDraft>());
        public Task<OffboardingObligationDraft[]> ReconcileSchedulingAsync(OffboardingCase item, string reference, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OffboardingObligationDraft>());
        public Task SeparateAsync(OffboardingCase item, string reference, CancellationToken ct) => Task.CompletedTask;
        public Task RevokeAccessAsync(OffboardingCase item, string reference, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Access(Guid company) : IOffboardingAccess
    {
        public Guid Company { get; set; } = company;
        public Guid UserId { get; private set; } = Guid.NewGuid();
        public Guid? EmployeeId { get; private set; }
        public HashSet<string> Permissions { get; private set; } = [];

        public void SetHr(Guid userId, IEnumerable<string> permissions)
        {
            UserId = userId;
            EmployeeId = null;
            Permissions = [.. permissions];
        }

        public void SetEmployee(Guid employeeId, Guid userId)
        {
            UserId = userId;
            EmployeeId = employeeId;
            Permissions = [OffboardingPermissions.Own];
        }

        public OffboardingActor Require(string permission, bool write)
        {
            if (!Permissions.Contains(permission)) throw new UnauthorizedAccessException();
            return new(Company, UserId, EmployeeId);
        }

        public bool Has(string permission, bool write) => Permissions.Contains(permission);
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
        public Guid ManualEmployeeUser { get; } = Guid.NewGuid();
        public Guid OtherEmployeeUser { get; } = Guid.NewGuid();
        public OffboardingEmployment ManualEmployee { get; }
        public OffboardingEmployment OtherEmployee { get; }
        public OffboardingEmployment[] Employees { get; }

        public Directory()
        {
            ManualEmployee = Make("EMP-1 Manual");
            OtherEmployee = Make("EMP-2 Other");
            var coordinator = new OffboardingEmployment(CoordinatorId, "EMP-3 Coordinator", Department, Position, null,
                new DateOnly(2025, 1, 1), true);
            Employees = [ManualEmployee, OtherEmployee, coordinator];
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

    private sealed class Sources : IOffboardingSourceDirectory
    {
        public Task<OffboardingSource[]> DiscoverAsync(Guid company, CancellationToken ct) => Task.FromResult(Array.Empty<OffboardingSource>());
        public Task<bool> HasOpenOnboardingAsync(Guid company, Guid employee, CancellationToken ct) => Task.FromResult(false);
    }
}
