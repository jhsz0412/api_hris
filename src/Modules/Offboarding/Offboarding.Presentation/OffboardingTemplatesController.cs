using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Offboarding.Application;

namespace Offboarding.Presentation;

[ApiController]
[Route("api/offboarding/templates")]
public sealed class OffboardingTemplatesController(TemplateService service) : ControllerBase
{
    private const string Read = "permission:" + OffboardingPermissions.TemplatesRead;
    private const string Manage = "permission:" + OffboardingPermissions.TemplatesManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<TemplateView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<TemplateOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<TemplateView> Create(TemplateInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<TemplateView> Update(Guid id, TemplateInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);
}
