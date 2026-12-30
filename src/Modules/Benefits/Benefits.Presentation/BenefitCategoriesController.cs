using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/categories")]
public sealed class BenefitCategoriesController(BenefitCatalogService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.PlansRead;
    private const string Manage = "permission:" + BenefitsPermissions.PlansManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitCategoryView[]> List(CancellationToken ct) => service.CategoriesAsync(ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitCategoryView> Create(BenefitCategoryInput input, CancellationToken ct) =>
        service.SaveCategoryAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitCategoryView> Update(Guid id, BenefitCategoryInput input, CancellationToken ct) =>
        service.SaveCategoryAsync(id, input, ct);
}
