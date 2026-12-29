using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Performance.Application;

namespace Performance.Presentation;

[ApiController]
[Route("api/performance")]
public sealed class SelfAssessmentsController(SelfAssessmentService service) : ControllerBase
{
    private const string Own = "permission:" + PerformancePermissions.Own;
    private const string Read = "permission:" + PerformancePermissions.EvaluationsRead;

    [HttpGet("mine/{id:guid}/self-assessment"), Authorize(Policy = Own)]
    public Task<OwnSelfAssessmentView> OwnAssessment(Guid id, CancellationToken ct) => service.OwnAsync(id, ct);

    [HttpPut("mine/{id:guid}/self-assessment"), Authorize(Policy = Own)]
    public Task<Guid> Save(Guid id, SelfAssessmentInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpGet("evaluations/{id:guid}/self-assessment"), Authorize(Policy = Read)]
    public Task<ReviewerSelfAssessmentView> Review(Guid id, CancellationToken ct) => service.ReviewerAsync(id, ct);

    [HttpPost("evaluations/{id:guid}/self-assessment/return"), Authorize(Policy = Read)]
    public Task<Guid> Return(Guid id, SelfAssessmentReturn input, CancellationToken ct) => service.ReturnAsync(id, input, ct);
}
