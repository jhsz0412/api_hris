using Approvals.Domain;
using Organization.Application.Interfaces;

namespace Approvals.Application;

public sealed class ApprovalWorkflowService(IApprovalAccess access, IApprovalWorkflowRepository workflows,
    IApprovalOrganizationDirectory organization, TimeProvider clock,
    IEnumerable<IApprovalConsumerRegistration>? registrations = null)
{
    public Task<ApprovalWorkflowSummary[]> ListAsync(CancellationToken ct) =>
        workflows.ListAsync(access.RequireCompany(management: false).CompanyId, ct);

    public async Task<ApprovalWorkflowDetails> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(management: false);
        var workflow = await GetCurrentAsync(actor.CompanyId, id, track: false, ct);
        var type = (await workflows.ApplicationTypesAsync(ct)).Single(x => x.Id == workflow.ApplicationTypeId);
        return Details(workflow, type.Code);
    }

    public async Task<ApprovalWorkflowOptions> OptionsAsync(CancellationToken ct)
    {
        var companyId = access.RequireCompany(management: false).CompanyId;
        var date = await TodayAsync(companyId, ct);
        var types = await workflows.ApplicationTypesAsync(ct);
        var employees = await organization.EmploymentsAsync(companyId, date, null, ct);
        var departments = await organization.DepartmentsAsync(companyId, null, ct);
        return new(types.Select(x => new ApprovalApplicationTypeOption(x.Code, x.Name, x.IsEnabled,
                x.IsConsumerAvailable || registrations?.Any(registration => registration.ApplicationTypeCode == x.Code) == true)).ToArray(),
            employees.Where(x => x.IsEligible).Select(EmployeeOption).ToArray(),
            departments.Select(x => new ApprovalDepartmentOption(x.Id, x.Code, x.Name)).ToArray(), date);
    }

    public async Task<ApprovalWorkflowDetails> SaveAsync(Guid? id, ApprovalWorkflowInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(management: true);
        if (input.Levels.Any(level => level is null)) throw new ArgumentException("Each approval level requires a configuration.");
        var type = await GetTypeAsync(input.ApplicationTypeCode, ct);
        var date = await TodayAsync(actor.CompanyId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var saved = await workflows.WriteAsync(actor.CompanyId, async () =>
        {
            var old = id is Guid key ? await GetCurrentAsync(actor.CompanyId, key, track: true, ct) : null;
            if (old is not null)
            {
                CheckVersion(old, input.RowVersion);
                if (type.Id != old.ApplicationTypeId || !string.Equals(input.Code.Trim(), old.Code, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The workflow code and application type are fixed after creation.");
            }
            var workflow = ApprovalWorkflow.Create(actor.CompanyId, type, input.Code, input.Name,
                old is null ? 1 : checked(old.Version + 1), input.ApprovalMode, input.MaximumLevels, input.CoverageMode,
                old?.IsActive ?? false, input.EffectiveFrom ?? throw new ArgumentException("An effective start date is required."),
                input.EffectiveTo, input.Levels.Select(l => new ApprovalLevelDefinition(l.LevelNumber, l.Name, l.CompletionRule,
                    l.ApproverEmployeeIds, l.AllowSelfApproval)), input.CoverageIds, now, actor.UserId, old?.WorkflowKey);

            if (old is null && await workflows.CodeExistsAsync(actor.CompanyId, type.Id, workflow.Code, ct))
                throw new InvalidOperationException("A workflow with that code already exists for this application type.");
            await ValidateReferencesAsync(workflow, date, ct);
            if (workflow.IsActive) await EnsureNoOverlapAsync(workflow, old?.Id, ct);

            old?.Retire(now, actor.UserId);
            workflows.Add(workflow);
            Audit(actor, workflow, old is null ? ApprovalEventType.WorkflowCreated : ApprovalEventType.WorkflowRevised, now);
            return workflow;
        }, ct);
        return Details(saved, type.Code);
    }

    public async Task<ApprovalWorkflowDetails> SetStatusAsync(Guid id, ApprovalWorkflowStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(management: true);
        var active = input.IsActive ?? throw new ArgumentException("An active status is required.");
        var now = clock.GetUtcNow().UtcDateTime;
        var date = active ? await TodayAsync(actor.CompanyId, ct) : default;
        var saved = await workflows.WriteAsync(actor.CompanyId, async () =>
        {
            var workflow = await GetCurrentAsync(actor.CompanyId, id, track: true, ct);
            CheckVersion(workflow, input.RowVersion);
            if (active == workflow.IsActive) return workflow;
            if (active)
            {
                var type = (await workflows.ApplicationTypesAsync(ct)).Single(x => x.Id == workflow.ApplicationTypeId);
                if (!type.IsEnabled) throw new InvalidOperationException("The application type is disabled.");
                await ValidateReferencesAsync(workflow, date, ct);
                await EnsureNoOverlapAsync(workflow, null, ct);
                workflow.Activate(now, actor.UserId);
            }
            else
            {
                workflow.Deactivate(now, actor.UserId);
            }

            Audit(actor, workflow, active ? ApprovalEventType.WorkflowActivated : ApprovalEventType.WorkflowDeactivated, now);
            return workflow;
        }, ct);
        var type = (await workflows.ApplicationTypesAsync(ct)).Single(x => x.Id == saved.ApplicationTypeId);
        return Details(saved, type.Code);
    }

    public Task<bool> ArchiveAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(management: true);
        var now = clock.GetUtcNow().UtcDateTime;
        return workflows.WriteAsync(actor.CompanyId, async () =>
        {
            var workflow = await GetCurrentAsync(actor.CompanyId, id, track: true, ct);
            CheckVersion(workflow, rowVersion);
            workflow.Archive(now, actor.UserId);
            Audit(actor, workflow, ApprovalEventType.WorkflowArchived, now);
            return true;
        }, ct);
    }

    public async Task<ApprovalRoutePreview> PreviewAsync(string applicationTypeCode, Guid applicantEmployeeId,
        DateOnly? businessDate, CancellationToken ct)
    {
        var companyId = access.RequireCompany(management: false).CompanyId;
        var type = await GetTypeAsync(applicationTypeCode, ct);
        var date = businessDate ?? await TodayAsync(companyId, ct);
        var applicant = (await organization.EmploymentsAsync(companyId, date, [applicantEmployeeId], ct)).SingleOrDefault()
            ?? throw new KeyNotFoundException("Applicant employment not found.");
        var applicantFacts = Facts(companyId, applicant);
        var candidates = await workflows.ActiveAsync(companyId, type.Id, date, ct);
        var workflow = ApprovalWorkflowSelection.Resolve(candidates, type, applicantFacts, date);
        workflow.EnsureComplete();
        var approvers = await organization.EmploymentsAsync(companyId, date, ApproverIds(workflow), ct);
        var byId = approvers.ToDictionary(x => x.EmployeeId);
        var facts = approvers.ToDictionary(x => x.EmployeeId, x => Facts(companyId, x));
        var levels = workflow.Levels.OrderBy(x => x.LevelNumber).Select(level =>
            new ApprovalResolvedLevel(level.LevelNumber, level.Name, level.CompletionRule, level.AllowSelfApproval,
                ApprovalRequest.ResolveApprovers(level, applicantFacts, facts).Select(id => EmployeeOption(byId[id])).ToArray())).ToArray();
        return new(Summary(workflow, type.Code), workflow.Id, date, EmployeeOption(applicant), levels);
    }

    private async Task ValidateReferencesAsync(ApprovalWorkflow workflow, DateOnly date, CancellationToken ct)
    {
        workflow.EnsureComplete();
        var approverIds = ApproverIds(workflow);
        var coverageEmployees = workflow.Coverage.Select(x => x.EmployeeId).OfType<Guid>().ToArray();
        var coverageDepartments = workflow.Coverage.Select(x => x.DepartmentId).OfType<Guid>().ToArray();
        var employees = (await organization.EmploymentsAsync(workflow.CompanyId, date,
            [.. approverIds.Union(coverageEmployees)], ct)).Where(x => x.IsEligible).Select(x => x.EmployeeId).ToHashSet();

        if (approverIds.Any(id => !employees.Contains(id)))
            throw new ArgumentException("Every approver must be an eligible employment in the selected company.");
        if (coverageEmployees.Any(id => !employees.Contains(id)))
            throw new ArgumentException("Coverage employees must be eligible employments in the selected company.");
        if (coverageDepartments.Length > 0 &&
            (await organization.DepartmentsAsync(workflow.CompanyId, coverageDepartments, ct)).Length != coverageDepartments.Length)
            throw new ArgumentException("Coverage departments must be active departments in the selected company.");
    }

    private async Task EnsureNoOverlapAsync(ApprovalWorkflow workflow, Guid? replacedRevisionId, CancellationToken ct)
    {
        var active = await workflows.ActiveAsync(workflow.CompanyId, workflow.ApplicationTypeId, null, ct);
        if (active.Any(other => other.Id != replacedRevisionId && workflow.Overlaps(other)))
            throw new InvalidOperationException("An active workflow overlaps these effective dates and coverage at the same priority.");
    }

    private async Task<ApprovalWorkflow> GetCurrentAsync(Guid companyId, Guid id, bool track, CancellationToken ct) =>
        await workflows.CurrentAsync(companyId, id, track, ct) ?? throw new KeyNotFoundException("Workflow not found.");

    private async Task<ApprovalApplicationType> GetTypeAsync(string code, CancellationToken ct) =>
        await workflows.ApplicationTypeAsync(code.Trim().ToUpperInvariant(), ct)
            ?? throw new ArgumentException("Unknown approval application type.");

    private async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(companyId, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    private void Audit(ApprovalActor actor, ApprovalWorkflow workflow, ApprovalEventType action, DateTime now) =>
        workflows.Add(new ApprovalAuditEvent(actor.CompanyId, action, actor.CorrelationId, now, workflowId: workflow.Id,
            actorUserId: actor.UserId, actorEmployeeId: actor.EmployeeId));

    private static void CheckVersion(ApprovalWorkflow workflow, byte[]? rowVersion)
    {
        if (rowVersion is null) throw new ArgumentException("The workflow row version is required.");
        if (!workflow.RowVersion.SequenceEqual(rowVersion))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private static Guid[] ApproverIds(ApprovalWorkflow workflow) =>
        workflow.Levels.SelectMany(x => x.Approvers).Select(x => x.ApproverEmployeeId).Distinct().ToArray();

    private static ApprovalEmployment Facts(Guid companyId, ApprovalOrganizationEmployment employee) =>
        new(companyId, employee.EmployeeId, employee.PersonId, employee.DepartmentId, employee.IsEligible);

    private static ApprovalEmployeeOption EmployeeOption(ApprovalOrganizationEmployment employee) =>
        new(employee.EmployeeId, employee.EmployeeNumber, employee.Name);

    private static ApprovalWorkflowSummary Summary(ApprovalWorkflow workflow, string type) =>
        new(workflow.WorkflowKey, type, workflow.Code, workflow.Name, workflow.Version, workflow.ApprovalMode,
            workflow.CoverageMode, workflow.IsActive, workflow.EffectiveFrom, workflow.EffectiveTo);

    private static ApprovalWorkflowDetails Details(ApprovalWorkflow workflow, string type) =>
        new(Summary(workflow, type), workflow.MaximumLevels,
            workflow.Coverage.Select(x => x.EmployeeId ?? x.DepartmentId!.Value).ToArray(),
            workflow.Levels.OrderBy(x => x.LevelNumber).Select(x => new ApprovalLevelInput(x.LevelNumber, x.Name,
                x.CompletionRule, x.Approvers.Select(a => a.ApproverEmployeeId).ToArray(), x.AllowSelfApproval)).ToArray(),
            workflow.RowVersion);
}
