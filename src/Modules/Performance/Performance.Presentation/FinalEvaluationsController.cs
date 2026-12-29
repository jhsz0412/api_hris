using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController, Route("api/performance")]
public sealed class FinalEvaluationsController(FinalEvaluationService service) : ControllerBase
{
    private const string Manage = "permission:" + PerformancePermissions.FinalManage;
    private const string Own = "permission:" + PerformancePermissions.Own;

    [HttpGet("evaluations/{id:guid}/final-review"), Authorize(Policy = Manage)]
    public Task<FinalReviewView> Final(Guid id, CancellationToken ct) => service.ReadAsync(id, ct);

    [HttpPost("evaluations/{id:guid}/final-review"), Authorize(Policy = Manage)]
    public Task<Guid> Start(Guid id, FinalReviewInput input, CancellationToken ct) => service.StartAsync(id, input, ct);

    [HttpPost("evaluations/{id:guid}/final-review/{result:guid}/commands"), Authorize(Policy = Manage)]
    public Task<Guid> Command(Guid id, Guid result, FinalReviewCommand command, CancellationToken ct) => service.CommandAsync(id, result, command, ct);

    [HttpGet("mine/{id:guid}/results"), Authorize(Policy = Own)]
    public Task<ReleasedEvaluationView[]> Released(Guid id, CancellationToken ct) => service.ReleasedAsync(id, ct);

    [HttpPost("mine/{id:guid}/results/{result:guid}/acknowledgment"), Authorize(Policy = Own)]
    public Task<Guid> Acknowledge(Guid id, Guid result, FinalAcknowledgment input, CancellationToken ct) =>
        service.AcknowledgeAsync(id, result, input, ct);
}
