using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Presentation;

[ApiController]
[Route("api/overtime/requests")]
public sealed class OvertimeRequestsController(OvertimeRequestService service) : ControllerBase
{
    private const string Read = "permission:" + OvertimePermissions.RequestsRead;
    private const string Manage = "permission:" + OvertimePermissions.RequestsManage;
    private const string Review = "permission:" + OvertimePermissions.RequestsReview;

    [HttpGet, Authorize(Policy = Read)]
    public Task<OvertimeRequestRow[]> List(DateOnly? from, DateOnly? to, OvertimeRequestState? state, Guid? employee, int offset, CancellationToken ct) =>
        service.ListAsync(from, to, state, offset, ct, employee: employee);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<OvertimeEmployeeChoice[]> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("evidence/{employee:guid}"), Authorize(Policy = Manage)]
    public Task<OvertimeEvidenceChoice[]> Evidence(Guid employee, CancellationToken ct) => service.EvidenceAsync(employee, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<OvertimeRequestView> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost("preview"), Authorize(Policy = Manage)]
    public Task<OvertimePreview> Preview(Guid? requestId, OvertimeDraft input, CancellationToken ct) => service.PreviewAsync(requestId, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<OvertimeRequestView> Save(Guid id, OvertimeDraftWrite input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = Manage)]
    public Task<OvertimeRequestView> Submit(Guid id, OvertimeAction input, CancellationToken ct) => service.SubmitAsync(id, input, ct);

    [HttpPost("{id:guid}/withdraw"), Authorize(Policy = Manage)]
    public Task<OvertimeRequestView> Withdraw(Guid id, OvertimeAction input, CancellationToken ct) => service.WithdrawAsync(id, input, ct);

    [HttpPost("{id:guid}/return"), Authorize(Policy = Review)]
    public Task<OvertimeRequestView> Return(Guid id, OvertimeReviewAction input, CancellationToken ct) =>
        service.ReviewAsync(id, input, OvertimeRequestState.Returned, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = Review)]
    public Task<OvertimeRequestView> Cancel(Guid id, OvertimeReviewAction input, CancellationToken ct) =>
        service.ReviewAsync(id, input, OvertimeRequestState.Cancelled, ct);

    [HttpPost("{id:guid}/partial"), Authorize(Policy = Review)]
    public Task<OvertimeRequestView> Partial(Guid id, OvertimePartialApproval input, CancellationToken ct) =>
        service.ProposePartialAsync(id, input, ct);
}
