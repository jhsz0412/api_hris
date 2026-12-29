using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;
using Performance.Domain;

namespace Performance.Presentation;

[ApiController, Route("api/performance/evaluations")]
[Authorize(Policy = "permission:" + PerformancePermissions.EvaluationsRead)]
public sealed class SupervisorReviewsController(SupervisorReviewService service) : ControllerBase
{
    [HttpGet("review-queue")]
    public Task<PerformanceEvaluationRow[]> Queue(Guid? period, CancellationToken ct) => service.QueueAsync(period, ct);

    [HttpGet("{id:guid}/supervisor-review")]
    public Task<SupervisorReviewView> Review(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("{id:guid}/supervisor-review/preview")]
    public Task<EvaluationScore> Preview(Guid id, SupervisorReviewContent input, CancellationToken ct) => service.PreviewAsync(id, input, ct);

    [HttpPut("{id:guid}/supervisor-review")]
    public Task<Guid> Save(Guid id, SupervisorReviewInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/supervisor-review/return"), Authorize(Policy = "permission:" + PerformancePermissions.EvaluationsManage)]
    public Task<Guid> Return(Guid id, SupervisorReviewReturn input, CancellationToken ct) => service.ReturnAsync(id, input, ct);
}
