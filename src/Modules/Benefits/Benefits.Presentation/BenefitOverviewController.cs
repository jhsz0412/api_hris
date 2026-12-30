using System.Text;
using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits")]
public sealed class BenefitOverviewController(BenefitOverviewService overview, BenefitHandoffService handoffs) : ControllerBase
{
    [HttpGet("overview"), Authorize(Policy = "permission:" + BenefitsPermissions.OverviewRead)]
    public Task<BenefitOverviewView> Overview([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] Guid? department, CancellationToken ct) => overview.GetAsync(from, to, department, ct);

    [HttpGet("handoffs"), Authorize(Policy = "permission:" + BenefitsPermissions.HandoffRead)]
    public Task<BenefitHandoffView[]> Handoffs(CancellationToken ct) => handoffs.ListAsync(ct);

    [HttpPost("handoffs"), Authorize(Policy = "permission:" + BenefitsPermissions.HandoffManage)]
    public Task<Guid> Prepare(BenefitHandoffInput input, CancellationToken ct) => handoffs.PrepareAsync(input, ct);

    [HttpGet("handoffs/export"), Authorize(Policy = "permission:" + BenefitsPermissions.HandoffRead)]
    public async Task<FileContentResult> Export(CancellationToken ct) =>
        File(Encoding.UTF8.GetBytes(await handoffs.ExportAsync(ct)), "text/csv; charset=utf-8", "benefit-handoffs.csv");
}
