using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/providers")]
public sealed class BenefitProvidersController(BenefitCatalogService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.ProvidersRead;
    private const string Manage = "permission:" + BenefitsPermissions.ProvidersManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitProviderView[]> List(CancellationToken ct) => service.ProvidersAsync(ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitProviderView> Create(BenefitProviderInput input, CancellationToken ct) =>
        service.SaveProviderAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitProviderView> Update(Guid id, BenefitProviderInput input, CancellationToken ct) =>
        service.SaveProviderAsync(id, input, ct);
}
