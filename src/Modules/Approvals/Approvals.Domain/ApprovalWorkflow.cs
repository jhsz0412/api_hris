namespace Approvals.Domain;

public sealed record ApprovalLevelDefinition(int LevelNumber, string Name, ApprovalCompletionRule CompletionRule,
    IReadOnlyCollection<Guid> ApproverEmployeeIds, bool AllowSelfApproval = false);

public sealed class ApprovalWorkflow : ICompanyApprovalRecord
{
    private readonly List<ApprovalWorkflowLevel> levels = [];
    private readonly List<ApprovalWorkflowCoverage> coverage = [];

    private ApprovalWorkflow() { }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid WorkflowKey { get; private init; }
    public Guid CompanyId { get; private init; }
    public Guid ApplicationTypeId { get; private init; }
    public string Code { get; private init; } = null!;
    public string Name { get; private init; } = null!;
    public int Version { get; private init; }
    public ApprovalMode ApprovalMode { get; private init; }
    public int MaximumLevels { get; private init; }
    public ApprovalCoverageMode CoverageMode { get; private init; }
    public bool IsActive { get; private set; }
    public bool IsArchived { get; private set; }
    public DateOnly EffectiveFrom { get; private init; }
    public DateOnly? EffectiveTo { get; private init; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private init; }
    public Guid? CreatedByUserId { get; private init; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public IReadOnlyList<ApprovalWorkflowLevel> Levels => levels.AsReadOnly();
    public IReadOnlyList<ApprovalWorkflowCoverage> Coverage => coverage.AsReadOnly();

    public static ApprovalWorkflow Create(Guid companyId, ApprovalApplicationType applicationType, string code,
        string name, int version, ApprovalMode mode, int maximumLevels, ApprovalCoverageMode coverageMode,
        bool isActive, DateOnly effectiveFrom, DateOnly? effectiveTo, IEnumerable<ApprovalLevelDefinition> definitions,
        IEnumerable<Guid> coverageIds, DateTime nowUtc, Guid? actorUserId = null, Guid? workflowKey = null)
    {
        if (!applicationType.IsEnabled) throw new InvalidOperationException("The application type is disabled.");
        ApprovalRules.Defined(mode);
        ApprovalRules.Defined(coverageMode);
        if (version < 1 || maximumLevels < 1) throw new ArgumentException("Version and maximum levels must be positive.");
        if (effectiveTo < effectiveFrom) throw new ArgumentException("Workflow end date precedes its start date.");

        var orderedLevels = definitions.OrderBy(x => x.LevelNumber).ToArray();
        if (orderedLevels.Length == 0 || orderedLevels.Length > maximumLevels ||
            orderedLevels.Where((x, index) => x.LevelNumber != index + 1).Any())
            throw new ArgumentException("Workflow levels must be consecutive from 1 and within the configured maximum.");

        var ids = coverageIds.ToArray();
        if ((coverageMode == ApprovalCoverageMode.AllEmployees) != (ids.Length == 0) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Select unique coverage entries for employees or departments only.");

        var workflowCode = ApprovalRules.Text(code, 50, nameof(code)).ToUpperInvariant();
        if (!workflowCode.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ArgumentException("Workflow codes may contain letters, digits, dots, underscores and hyphens.", nameof(code));

        var id = Guid.NewGuid();
        var workflow = new ApprovalWorkflow
        {
            Id = id, WorkflowKey = ApprovalRules.Id(workflowKey ?? id, nameof(workflowKey)),
            CompanyId = ApprovalRules.Id(companyId, nameof(companyId)), ApplicationTypeId = applicationType.Id,
            Code = workflowCode,
            Name = ApprovalRules.Text(name, 150, nameof(name)), Version = version, ApprovalMode = mode,
            MaximumLevels = maximumLevels, CoverageMode = coverageMode, IsActive = isActive,
            EffectiveFrom = effectiveFrom, EffectiveTo = effectiveTo,
            CreatedAtUtc = ApprovalRules.Utc(nowUtc), CreatedByUserId = actorUserId
        };
        workflow.levels.AddRange(orderedLevels.Select(x => new ApprovalWorkflowLevel(workflow, x)));
        workflow.coverage.AddRange(ids.Select(id => new ApprovalWorkflowCoverage(workflow, id)));
        return workflow;
    }

    public void Deactivate(DateTime nowUtc, Guid? actorUserId = null)
    {
        if (!IsActive) throw new InvalidOperationException("The workflow is already inactive.");
        SetActive(false, nowUtc, actorUserId);
    }

    public void Activate(DateTime nowUtc, Guid? actorUserId = null)
    {
        if (IsArchived) throw new InvalidOperationException("An archived workflow cannot be activated.");
        SetActive(true, nowUtc, actorUserId);
    }

    public void Retire(DateTime nowUtc, Guid? actorUserId = null) => SetActive(false, nowUtc, actorUserId);

    public void Archive(DateTime nowUtc, Guid? actorUserId = null)
    {
        Retire(nowUtc, actorUserId);
        IsArchived = true;
    }

    public void EnsureComplete()
    {
        if (levels.Count == 0 || levels.Count > MaximumLevels ||
            levels.Select(x => x.LevelNumber).Order().Where((number, index) => number != index + 1).Any() ||
            levels.Any(x => x.Approvers.Count == 0))
            throw new InvalidOperationException("Each consecutive workflow level must have at least one approver.");
        if ((CoverageMode == ApprovalCoverageMode.AllEmployees) != (coverage.Count == 0))
            throw new InvalidOperationException("The workflow coverage entries do not match its coverage mode.");
    }

    private void SetActive(bool active, DateTime nowUtc, Guid? actorUserId)
    {
        UpdatedAtUtc = ApprovalRules.Utc(nowUtc);
        UpdatedByUserId = actorUserId;
        IsActive = active;
    }

    public bool Overlaps(ApprovalWorkflow other) =>
        other.IsActive && other.Id != Id && other.CompanyId == CompanyId &&
        other.ApplicationTypeId == ApplicationTypeId && other.CoverageMode == CoverageMode &&
        (EffectiveTo is null || other.EffectiveFrom <= EffectiveTo) &&
        (other.EffectiveTo is null || EffectiveFrom <= other.EffectiveTo) &&
        (CoverageMode == ApprovalCoverageMode.AllEmployees ||
            Coverage.Any(entry => other.Coverage.Any(candidate =>
                entry.EmployeeId == candidate.EmployeeId && entry.DepartmentId == candidate.DepartmentId)));
    internal bool Covers(ApprovalEmployment applicant, DateOnly businessDate) =>
        IsActive && !IsArchived && CompanyId == applicant.CompanyId && applicant.IsEligible &&
        EffectiveFrom <= businessDate && (EffectiveTo is null || businessDate <= EffectiveTo) &&
        (CoverageMode == ApprovalCoverageMode.AllEmployees ||
            coverage.Any(x => x.DepartmentId == applicant.DepartmentId && x.DepartmentId.HasValue ||
                              x.EmployeeId == applicant.EmployeeId));
}

public sealed class ApprovalWorkflowLevel : ICompanyApprovalRecord
{
    private readonly List<ApprovalWorkflowApprover> approvers = [];
    private ApprovalWorkflowLevel() { }

    internal ApprovalWorkflowLevel(ApprovalWorkflow workflow, ApprovalLevelDefinition definition)
    {
        ApprovalRules.Defined(definition.CompletionRule);
        WorkflowId = workflow.Id;
        CompanyId = workflow.CompanyId;
        LevelNumber = definition.LevelNumber;
        Name = ApprovalRules.Text(definition.Name, 150, nameof(definition.Name));
        CompletionRule = definition.CompletionRule;
        AllowSelfApproval = definition.AllowSelfApproval;
        var ids = definition.ApproverEmployeeIds.ToArray();
        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Each workflow level requires one or more unique approvers.");
        approvers.AddRange(ids.Select(id => new ApprovalWorkflowApprover(this, id)));
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid WorkflowId { get; private init; }
    public int LevelNumber { get; private init; }
    public string Name { get; private init; } = null!;
    public ApprovalCompletionRule CompletionRule { get; private init; }
    public bool AllowSelfApproval { get; private init; }
    public IReadOnlyList<ApprovalWorkflowApprover> Approvers => approvers.AsReadOnly();
}

public sealed class ApprovalWorkflowApprover : ICompanyApprovalRecord
{
    private ApprovalWorkflowApprover() { }

    internal ApprovalWorkflowApprover(ApprovalWorkflowLevel level, Guid employeeId)
    {
        WorkflowLevelId = level.Id;
        CompanyId = level.CompanyId;
        ApproverEmployeeId = ApprovalRules.Id(employeeId, nameof(employeeId));
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid WorkflowLevelId { get; private init; }
    public Guid CompanyId { get; private init; }
    public Guid ApproverEmployeeId { get; private init; }
}

public sealed class ApprovalWorkflowCoverage : ICompanyApprovalRecord
{
    private ApprovalWorkflowCoverage() { }

    internal ApprovalWorkflowCoverage(ApprovalWorkflow workflow, Guid coverageId)
    {
        WorkflowId = workflow.Id;
        CompanyId = workflow.CompanyId;
        CoverageMode = workflow.CoverageMode;
        ApprovalRules.Id(coverageId, nameof(coverageId));
        if (CoverageMode == ApprovalCoverageMode.Departments) DepartmentId = coverageId;
        else EmployeeId = coverageId;
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid WorkflowId { get; private init; }
    public Guid CompanyId { get; private init; }
    public ApprovalCoverageMode CoverageMode { get; private init; }
    public Guid? DepartmentId { get; private init; }
    public Guid? EmployeeId { get; private init; }
}

public static class ApprovalWorkflowSelection
{
    public static ApprovalWorkflow Resolve(IEnumerable<ApprovalWorkflow> workflows, ApprovalApplicationType applicationType,
        ApprovalEmployment applicant, DateTime submittedAtUtc, TimeZoneInfo companyTimeZone)
    {
        var localTime = TimeZoneInfo.ConvertTimeFromUtc(ApprovalRules.Utc(submittedAtUtc), companyTimeZone);
        return Resolve(workflows, applicationType, applicant, DateOnly.FromDateTime(localTime));
    }

    public static ApprovalWorkflow Resolve(IEnumerable<ApprovalWorkflow> workflows, ApprovalApplicationType applicationType,
        ApprovalEmployment applicant, DateOnly businessDate)
    {
        if (!applicationType.IsEnabled) throw new InvalidOperationException("The application type is disabled.");
        if (!applicant.IsEligible) throw new InvalidOperationException("The applicant is not eligible for this application.");
        var highestPriority = workflows
            .Where(x => x.ApplicationTypeId == applicationType.Id && x.Covers(applicant, businessDate))
            .GroupBy(x => x.CoverageMode).OrderBy(x => x.Key).FirstOrDefault();
        if (highestPriority is null) throw new InvalidOperationException("No approval workflow covers this applicant.");
        if (highestPriority.Skip(1).Any())
            throw new InvalidOperationException("Multiple approval workflows match the applicant at the same coverage priority.");
        return highestPriority.First();
    }
}
