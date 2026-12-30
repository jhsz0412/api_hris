using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/types")]
public sealed class BenefitTypesController(BenefitCatalogService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.PlansRead;
    private const string Manage = "permission:" + BenefitsPermissions.PlansManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitTypeView[]> List(CancellationToken ct) => service.TypesAsync(ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitTypeView> Create(BenefitTypeInput input, CancellationToken ct) =>
        service.SaveTypeAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitTypeView> Update(Guid id, BenefitTypeInput input, CancellationToken ct) =>
        service.SaveTypeAsync(id, input, ct);
}
