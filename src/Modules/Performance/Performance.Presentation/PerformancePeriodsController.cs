using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController]
[Route("api/performance/periods")]
public sealed class PerformancePeriodsController(PerformancePeriodService service) : ControllerBase
{
    private const string Read = "permission:" + PerformancePermissions.PeriodsRead;
    private const string Manage = "permission:" + PerformancePermissions.PeriodsManage;
    private const string ManageAssignments = "permission:" + PerformancePermissions.EvaluationsManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<PerformancePeriodView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<PerformancePeriodOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}/history"), Authorize(Policy = Read)]
    public Task<PerformanceHistoryView[]> History(Guid id, CancellationToken ct) => service.HistoryAsync(id, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<Guid> Create(PerformancePeriodInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<Guid> Update(Guid id, PerformancePeriodInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/commands"), Authorize(Policy = Manage)]
    public Task<Guid> Command(Guid id, PerformancePeriodCommand command, CancellationToken ct) => service.CommandAsync(id, command, ct);

    [HttpGet("{id:guid}/candidates"), Authorize(Policy = ManageAssignments)]
    public Task<PerformanceAssignmentChoice[]> Candidates(Guid id, CancellationToken ct) => service.CandidatesAsync(id, ct);

    [HttpPost("{id:guid}/assignments"), Authorize(Policy = ManageAssignments)]
    public Task<Guid[]> Assign(Guid id, PerformanceAssignmentInput input, CancellationToken ct) => service.AssignAsync(id, input, ct);
}

[ApiController]
[Route("api/performance/evaluations")]
public sealed class EmployeeEvaluationsController(PerformancePeriodService service) : ControllerBase
{
    private const string Read = "permission:" + PerformancePermissions.EvaluationsRead;
    private const string Manage = "permission:" + PerformancePermissions.EvaluationsManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<PerformanceEvaluationRow[]> List(Guid? period, Guid? employee, CancellationToken ct) =>
        service.EvaluationsAsync(period, employee, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<PerformanceEvaluationDetail> Evaluation(Guid id, CancellationToken ct) => service.EvaluationAsync(id, ct);

    [HttpGet("{id:guid}/reviewers"), Authorize(Policy = Manage)]
    public Task<PerformanceChoice[]> Reviewers(Guid id, CancellationToken ct) => service.ReviewersAsync(id, ct);

    [HttpPost("{id:guid}/commands"), Authorize(Policy = Manage)]
    public Task<Guid> Command(Guid id, PerformanceEvaluationInput input, CancellationToken ct) => service.EvaluationCommandAsync(id, input, ct);
}
