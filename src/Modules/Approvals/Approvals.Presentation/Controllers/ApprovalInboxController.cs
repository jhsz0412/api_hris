using Approvals.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

[ApiController, Route("api/approvals/inbox")]
public sealed class ApprovalInboxController(ApprovalInboxService inbox) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + ApprovalPermissions.InboxRead)]
    public Task<ApprovalInboxPage> List(CancellationToken ct, bool history = false, int offset = 0, int limit = 25) =>
        inbox.ListAsync(history, offset, limit, ct);

    [HttpGet("{companyId:guid}/{requestId:guid}"), Authorize(Policy = "permission:" + ApprovalPermissions.InboxRead)]
    public Task<ApprovalInboxRequest> Get(Guid companyId, Guid requestId, CancellationToken ct) =>
        inbox.GetAsync(companyId, requestId, ct);

    [HttpPost("{companyId:guid}/{requestId:guid}/tasks/{taskId:guid}/decision"),
        Authorize(Policy = "permission:" + ApprovalPermissions.Decide)]
    public Task<ApprovalDecisionResult> Decide(Guid companyId, Guid requestId, Guid taskId, ApprovalInboxDecision input, CancellationToken ct) =>
        inbox.DecideAsync(companyId, requestId, taskId, input, ct);
}
