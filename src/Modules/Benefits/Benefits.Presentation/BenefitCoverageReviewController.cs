using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/coverage-review")]
public sealed class BenefitCoverageReviewController(BenefitCoverageReviewService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.EnrollmentsRead;
    private const string Manage = "permission:" + BenefitsPermissions.EnrollmentsManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitCoverageReviewView> Queue(CancellationToken ct, [FromQuery] int withinDays = 30) =>
        service.QueueAsync(withinDays, ct);

    [HttpGet("employees/{employee:guid}/references"), Authorize(Policy = Read)]
    public Task<BenefitLifecycleReference[]> References(Guid employee, [FromQuery] Guid? enrollmentId, CancellationToken ct) =>
        service.ReferencesAsync(employee, enrollmentId, ct);

    [HttpPost("{id:guid}/review"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentHistoryView> Review(Guid id, BenefitCoverageReviewInput input, CancellationToken ct) =>
        service.ReviewAsync(id, input, ct);
}
