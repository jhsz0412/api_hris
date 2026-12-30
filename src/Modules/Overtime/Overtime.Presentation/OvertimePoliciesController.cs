using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;

namespace Overtime.Presentation;

[ApiController]
[Route("api/overtime/policies")]
public sealed class OvertimePoliciesController(OvertimePolicyService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + OvertimePermissions.PoliciesRead)]
    public Task<OvertimePolicyView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + OvertimePermissions.PoliciesRead)]
    public Task<OvertimePolicyOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpPost, Authorize(Policy = "permission:" + OvertimePermissions.PoliciesManage)]
    public Task<OvertimePolicyView> Publish(PublishOvertimePolicy input, CancellationToken ct) => service.PublishAsync(input, ct);
}
