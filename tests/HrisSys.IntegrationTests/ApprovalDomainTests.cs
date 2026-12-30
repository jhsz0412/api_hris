using Approvals.Domain;

namespace HrisSys.IntegrationTests;

public sealed class ApprovalDomainTests
{
    private static readonly ApprovalApplicationType Type = ApprovalApplicationType.Registered[0];
    private static readonly DateTime Now = new(2026, 12, 26, 16, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly LocalDate = new(2026, 12, 27);
    private static readonly TimeZoneInfo CompanyZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
    private readonly Guid companyId = Guid.NewGuid();
    private readonly Guid departmentId = Guid.NewGuid();
    private readonly Guid sourceId = Guid.NewGuid();

    [Fact]
    public void CoverageUsesCurrentEmploymentFactsAndInclusiveCompanyDates()
    {
        var applicant = Employment(departmentId);
        var all = Workflow(ApprovalCoverageMode.AllEmployees, []);
        var department = Workflow(ApprovalCoverageMode.Departments, [departmentId], end: LocalDate);
        var manual = Workflow(ApprovalCoverageMode.Employees, [applicant.EmployeeId], end: LocalDate);
        var candidates = new[] { all, department, manual };

        Assert.Same(manual, Resolve(candidates, applicant, Now));
        Assert.Same(department, Resolve(candidates, Employment(departmentId), Now));
        Assert.Same(all, Resolve(candidates, Employment(Guid.NewGuid()), Now));
        Assert.Same(all, Resolve(candidates, applicant, Now.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => Resolve(candidates, applicant, Now.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => Resolve(candidates, applicant with { IsEligible = false }, Now));
        Assert.Throws<InvalidOperationException>(() => Resolve(candidates, applicant with { CompanyId = Guid.NewGuid() }, Now));

        var ambiguous = Workflow(ApprovalCoverageMode.Employees, [applicant.EmployeeId]);
        Assert.Contains("same coverage priority",
            Assert.Throws<InvalidOperationException>(() => Resolve([.. candidates, ambiguous], applicant, Now)).Message);
        Assert.Same(manual, Resolve([.. candidates, Workflow(ApprovalCoverageMode.AllEmployees, [])], applicant, Now));
    }

    [Fact]
    public void SequentialSnapshotHonorsAllRequiredThenAnyOne()
    {
        var applicant = Employment();
        var one = Employment();
        var two = Employment();
        var workflow = Workflow(ApprovalCoverageMode.AllEmployees, [],
            [new(1, "Review", ApprovalCompletionRule.AllRequired, [one.EmployeeId, two.EmployeeId]),
             new(2, "Sign off", ApprovalCompletionRule.AnyOne, [one.EmployeeId, two.EmployeeId])]);
        var request = Submit(workflow, applicant, one, two);
        workflow.Deactivate(Now);
        var first = request.Levels[0];
        var second = request.Levels[1];

        Assert.Equal(ApprovalLevelStatus.Active, first.Status);
        Assert.Equal(ApprovalLevelStatus.Waiting, second.Status);
        Assert.Throws<InvalidOperationException>(() => Decide(request, second.Tasks[0]));
        Assert.Throws<UnauthorizedAccessException>(() =>
            request.RecordDecision(first.Tasks[0].Id, applicant.EmployeeId, ApprovalDecision.Approve, Now));

        Decide(request, first.Tasks[0]);
        Assert.Equal(ApprovalLevelStatus.Active, first.Status);
        Assert.Equal(ApprovalLevelStatus.Waiting, second.Status);
        Decide(request, first.Tasks[1]);
        Assert.Equal(ApprovalLevelStatus.Active, second.Status);
        Decide(request, second.Tasks[0]);
        Assert.Equal(ApprovalRequestStatus.Approved, request.Status);
        Assert.Equal(ApprovalTaskStatus.Closed, second.Tasks[1].Status);
        Assert.Null(second.Tasks[1].DecisionAtUtc);
        Assert.Equal("Sign off", second.NameSnapshot);
        Assert.Equal(3, request.DecisionCount);
        Assert.Equal(Now, request.CompletedAtUtc);
        Assert.Equal(ApprovalEventType.RequestApproved, ApprovalOutboxMessage.FromOutcome(request).EventType);
        Assert.Throws<InvalidOperationException>(() => Decide(request, second.Tasks[1]));
    }

    [Fact]
    public void ParallelRejectionPreservesDecisionsAndClosesOtherWork()
    {
        var applicant = Employment();
        var approver = Employment();
        var workflow = Workflow(ApprovalCoverageMode.AllEmployees, [],
            Enumerable.Range(1, 3).Select(n => new ApprovalLevelDefinition(n, $"Level {n}",
                ApprovalCompletionRule.AnyOne, [approver.EmployeeId])), mode: ApprovalMode.Parallel);
        var request = Submit(workflow, applicant, approver);
        Assert.All(request.Levels, level => Assert.Equal(ApprovalLevelStatus.Active, level.Status));

        Decide(request, request.Levels[0].Tasks[0]);
        Assert.Equal(ApprovalRequestStatus.Pending, request.Status);
        Decide(request, request.Levels[1].Tasks[0], ApprovalDecision.Reject);
        Assert.Equal(ApprovalRequestStatus.Rejected, request.Status);
        Assert.Equal(
            [ApprovalLevelStatus.Approved, ApprovalLevelStatus.Rejected, ApprovalLevelStatus.Closed],
            request.Levels.Select(x => x.Status));
        Assert.Equal(ApprovalTaskStatus.Closed, request.Levels[2].Tasks[0].Status);
        Assert.Equal(ApprovalEventType.RequestRejected, ApprovalOutboxMessage.FromOutcome(request).EventType);

        var resubmission = Submit(workflow, applicant, approver);
        Assert.Equal(request.SourceRecordId, resubmission.SourceRecordId);
        Assert.NotEqual(request.SubmissionKey, resubmission.SubmissionKey);
        Assert.Equal(ApprovalRequestStatus.Pending, resubmission.Status);
    }

    [Fact]
    public void SelfApprovalChecksBothEmploymentAndSharedPerson()
    {
        var applicant = Employment();
        var samePerson = Employment() with { PersonId = applicant.PersonId };
        var differentPerson = Employment();
        ApprovalWorkflow Assigned(bool allowSelf, params Guid[] approvers) => Workflow(ApprovalCoverageMode.AllEmployees, [],
            [new(1, "Review", ApprovalCompletionRule.AllRequired, approvers, allowSelf)]);

        Assert.Throws<InvalidOperationException>(() =>
            Submit(Assigned(false, applicant.EmployeeId, samePerson.EmployeeId), applicant, applicant, samePerson));
        var request = Submit(Assigned(false, samePerson.EmployeeId, differentPerson.EmployeeId), applicant, samePerson, differentPerson);
        Assert.Equal(differentPerson.EmployeeId, Assert.Single(Assert.Single(request.Levels).Tasks).ApproverEmployeeId);
        Assert.Equal(2, Submit(Assigned(true, applicant.EmployeeId, samePerson.EmployeeId), applicant, applicant, samePerson).Levels[0].Tasks.Count);
        Assert.Throws<InvalidOperationException>(() => ApprovalRequest.SnapshotSubmission(Type, [Assigned(true, differentPerson.EmployeeId)],
            sourceId, Guid.NewGuid(), applicant, new Dictionary<Guid, ApprovalEmployment> { [differentPerson.EmployeeId] = differentPerson },
            Now, CompanyZone, requireIndependentApproval: true));

        Assert.Throws<InvalidOperationException>(() => Submit(Assigned(true, differentPerson.EmployeeId), applicant));
        Assert.Throws<InvalidOperationException>(() => Submit(Assigned(true, differentPerson.EmployeeId), applicant,
            differentPerson with { CompanyId = Guid.NewGuid() }));
        Assert.Throws<InvalidOperationException>(() => Submit(Assigned(true, differentPerson.EmployeeId), applicant,
            differentPerson with { IsEligible = false }));
    }

    [Fact]
    public void InvalidWorkflowDefinitionsAreRejected()
    {
        var id = Guid.NewGuid();
        var valid = new ApprovalLevelDefinition(1, "Review", ApprovalCompletionRule.AnyOne, [id]);
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [], []));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [], [valid, valid]));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [], [valid with { LevelNumber = 2 }]));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [],
            [valid, valid with { LevelNumber = 2 }], maximumLevels: 1));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [],
            [valid with { ApproverEmployeeIds = [id, id] }]));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [id]));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.Departments, []));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.Employees, [id, id]));
        Assert.Throws<ArgumentException>(() => Workflow(ApprovalCoverageMode.AllEmployees, [], end: LocalDate.AddDays(-1)));
    }

    private ApprovalEmployment Employment(Guid? department = null) =>
        new(companyId, Guid.NewGuid(), Guid.NewGuid(), department, true);

    private ApprovalWorkflow Workflow(ApprovalCoverageMode coverage, Guid[] ids,
        IEnumerable<ApprovalLevelDefinition>? levels = null, DateOnly? end = null,
        ApprovalMode mode = ApprovalMode.Sequential, int maximumLevels = 3) =>
        ApprovalWorkflow.Create(companyId, Type, "TEST", "Test approval", 1, mode, maximumLevels, coverage, true,
            LocalDate, end, levels ?? [new(1, "Review", ApprovalCompletionRule.AnyOne, [Guid.NewGuid()])], ids, Now);

    private static ApprovalWorkflow Resolve(IEnumerable<ApprovalWorkflow> workflows, ApprovalEmployment applicant, DateTime time) =>
        ApprovalWorkflowSelection.Resolve(workflows, Type, applicant, time, CompanyZone);

    private ApprovalRequest Submit(ApprovalWorkflow workflow, ApprovalEmployment applicant, params ApprovalEmployment[] approvers) =>
        ApprovalRequest.SnapshotSubmission(Type, [workflow], sourceId, Guid.NewGuid(), applicant,
            approvers.ToDictionary(x => x.EmployeeId), Now, CompanyZone);

    private static void Decide(ApprovalRequest request, ApprovalTask task, ApprovalDecision decision = ApprovalDecision.Approve) =>
        request.RecordDecision(task.Id, task.ApproverEmployeeId, decision, Now,
            decision == ApprovalDecision.Reject ? "Requires correction." : null);
}
