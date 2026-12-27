using Approvals.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

[ApiController, Route("api/approvals/workflows")]
public sealed class ApprovalWorkflowsController(ApprovalWorkflowService workflows) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + ApprovalPermissions.Read)]
    public Task<ApprovalWorkflowSummary[]> List(CancellationToken ct) => workflows.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + ApprovalPermissions.Read)]
    public Task<ApprovalWorkflowDetails> Get(Guid id, CancellationToken ct) => workflows.GetAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + ApprovalPermissions.Read)]
    public Task<ApprovalWorkflowOptions> Options(CancellationToken ct) => workflows.OptionsAsync(ct);

    [HttpGet("route-preview"), Authorize(Policy = "permission:" + ApprovalPermissions.Read)]
    public Task<ApprovalRoutePreview> Preview([FromQuery] string applicationTypeCode, [FromQuery] Guid applicantEmployeeId,
        [FromQuery] DateOnly? businessDate, CancellationToken ct) =>
        workflows.PreviewAsync(applicationTypeCode, applicantEmployeeId, businessDate, ct);

    [HttpPost, Authorize(Policy = "permission:" + ApprovalPermissions.Manage)]
    public async Task<ActionResult<ApprovalWorkflowDetails>> Create(ApprovalWorkflowInput input, CancellationToken ct)
    {
        var created = await workflows.SaveAsync(null, input, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Workflow.Id }, created);
    }

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + ApprovalPermissions.Manage)]
    public Task<ApprovalWorkflowDetails> Update(Guid id, ApprovalWorkflowInput input, CancellationToken ct) =>
        workflows.SaveAsync(id, input, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:" + ApprovalPermissions.Manage)]
    public Task<ApprovalWorkflowDetails> Status(Guid id, ApprovalWorkflowStatusInput input, CancellationToken ct) =>
        workflows.SetStatusAsync(id, input, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:" + ApprovalPermissions.Manage)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] byte[]? rowVersion, CancellationToken ct)
    {
        await workflows.ArchiveAsync(id, rowVersion, ct);
        return NoContent();
    }
}
