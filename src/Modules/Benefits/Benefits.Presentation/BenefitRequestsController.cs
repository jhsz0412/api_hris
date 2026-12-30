using Benefits.Application;
using Benefits.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/requests")]
public sealed class BenefitRequestsController(BenefitRequestService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.RequestsRead;
    private const string Manage = "permission:" + BenefitsPermissions.RequestsManage;
    private const string Settlement = "permission:" + BenefitsPermissions.SettlementManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitRequestView[]> List(Guid? employeeId, BenefitRequestStatus? status, CancellationToken ct) =>
        service.ListAsync(employeeId, status, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<BenefitRequestView> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/history"), Authorize(Policy = Read)]
    public Task<BenefitRequestEventView[]> History(Guid id, CancellationToken ct) => service.HistoryAsync(id, ct);

    [HttpGet("evidence/{employeeId:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitEvidence[]> Evidence(Guid employeeId, CancellationToken ct) => service.EvidenceAsync(employeeId, ct);

    [HttpPut("{id:guid}/draft"), Authorize(Policy = Manage)]
    public Task<BenefitRequestView> Create(Guid id, BenefitRequestInput input, CancellationToken ct) =>
        service.SaveDraftAsync(id, input, true, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitRequestView> Update(Guid id, BenefitRequestInput input, CancellationToken ct) =>
        service.SaveDraftAsync(id, input, false, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = Manage)]
    public Task<BenefitRequestView> Submit(Guid id, BenefitSubmitInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input, ct);

    [HttpPost("{id:guid}/decision"), Authorize(Policy = Manage)]
    public Task<BenefitRequestView> Decide(Guid id, BenefitDecisionInput input, CancellationToken ct) =>
        service.DecideAsync(id, input, ct);

    [HttpPost("{id:guid}/reverse"), Authorize(Policy = Manage)]
    public Task<BenefitRequestView> Reverse(Guid id, BenefitDecisionInput input, CancellationToken ct) =>
        service.ReverseAsync(id, input, ct);

    [HttpPost("{id:guid}/settle"), Authorize(Policy = Settlement)]
    public Task<BenefitRequestView> Settle(Guid id, BenefitSettlementInput input, CancellationToken ct) =>
        service.SettleAsync(id, input, ct);
}
