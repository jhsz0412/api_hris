using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/plans")]
public sealed class BenefitPlansController(BenefitPlanService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.PlansRead;
    private const string Manage = "permission:" + BenefitsPermissions.PlansManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitPlanView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = Read)]
    public Task<BenefitPlanOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}/revisions"), Authorize(Policy = Read)]
    public Task<BenefitPlanRevisionView[]> Revisions(Guid id, CancellationToken ct) => service.RevisionsAsync(id, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitPlanView> Create(BenefitPlanInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitPlanView> Update(Guid id, BenefitPlanInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/publish"), Authorize(Policy = Manage)]
    public Task<BenefitPlanView> Publish(Guid id, BenefitPlanAction input, CancellationToken ct) =>
        service.PublishAsync(id, input, ct);

    [HttpPost("{id:guid}/deactivate"), Authorize(Policy = Manage)]
    public Task<BenefitPlanView> Deactivate(Guid id, BenefitPlanAction input, CancellationToken ct) =>
        service.DeactivateAsync(id, input, ct);
}
