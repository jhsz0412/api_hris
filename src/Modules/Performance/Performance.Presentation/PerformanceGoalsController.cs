using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController, Authorize]
[Route("api/performance/{workspace:regex(^(evaluations|mine)$)}/{evaluationId:guid}/goals")]
public sealed class PerformanceGoalsController(PerformanceGoalService service) : ControllerBase
{
    [HttpGet]
    public Task<PerformanceGoalsView> List(string workspace, Guid evaluationId, CancellationToken ct) =>
        service.ListAsync(evaluationId, IsSelf(workspace), ct);

    [HttpPost]
    public Task<Guid> Create(string workspace, Guid evaluationId, PerformanceGoalInput input, CancellationToken ct) =>
        service.SaveAsync(evaluationId, null, input, IsSelf(workspace), ct);

    [HttpPut("{id:guid}")]
    public Task<Guid> Update(string workspace, Guid evaluationId, Guid id, PerformanceGoalInput input, CancellationToken ct) =>
        service.SaveAsync(evaluationId, id, input, IsSelf(workspace), ct);

    [HttpPost("{id:guid}/commands")]
    public Task<Guid> Command(string workspace, Guid evaluationId, Guid id, PerformanceGoalCommand input, CancellationToken ct) =>
        service.CommandAsync(evaluationId, id, input, IsSelf(workspace), ct);

    private static bool IsSelf(string workspace) => string.Equals(workspace, "mine", StringComparison.OrdinalIgnoreCase);
}

[ApiController, Route("api/performance/mine")]
[Authorize(Policy = "permission:" + PerformancePermissions.Own)]
public sealed class MyPerformanceController(PerformancePeriodService service) : ControllerBase
{
    [HttpGet]
    public Task<OwnPerformanceAssignment[]> List(CancellationToken ct) => service.MineAsync(ct);
}
