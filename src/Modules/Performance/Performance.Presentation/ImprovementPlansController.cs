using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController, Route("api/performance")]
public sealed class ImprovementPlansController(ImprovementPlanService service) : ControllerBase
{
    private const string Own = "permission:" + PerformancePermissions.Own;
    private const string Read = "permission:" + PerformancePermissions.PlansRead;
    private const string Manage = "permission:" + PerformancePermissions.PlansManage;

    [HttpGet("plans"), Authorize(Policy = Read)]
    public Task<ImprovementPlanRow[]> List(Guid? employee, CancellationToken ct) => service.ListAsync(false, employee, ct);

    [HttpGet("plans/{id:guid}"), Authorize(Policy = Read)]
    public Task<ImprovementPlanDetail> Detail(Guid id, CancellationToken ct) => service.DetailAsync(id, false, ct);

    [HttpGet("plans/options"), Authorize(Policy = Manage)]
    public Task<ImprovementPlanOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("plans/result-options"), Authorize(Policy = Manage)]
    public Task<PerformanceChoice[]> Results(Guid employee, CancellationToken ct) => service.ResultOptionsAsync(employee, ct);

    [HttpPost("plans"), Authorize(Policy = Manage)]
    public Task<Guid> Create(ImprovementPlanInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("plans/{id:guid}"), Authorize(Policy = Manage)]
    public Task<Guid> Update(Guid id, ImprovementPlanInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPost("plans/{id:guid}/commands"), Authorize(Policy = Manage)]
    public Task<Guid> Command(Guid id, ImprovementPlanCommand command, CancellationToken ct) => service.CommandAsync(id, command, ct);

    [HttpGet("mine/plans"), Authorize(Policy = Own)]
    public Task<ImprovementPlanRow[]> Mine(CancellationToken ct) => service.ListAsync(true, null, ct);

    [HttpGet("mine/plans/{id:guid}"), Authorize(Policy = Own)]
    public Task<ImprovementPlanDetail> OwnPlan(Guid id, CancellationToken ct) => service.DetailAsync(id, true, ct);

    [HttpPost("mine/plans/{id:guid}/acknowledgment"), Authorize(Policy = Own)]
    public Task<Guid> Acknowledge(Guid id, ImprovementPlanAcknowledgment input, CancellationToken ct) => service.AcknowledgeAsync(id, input, ct);
}
