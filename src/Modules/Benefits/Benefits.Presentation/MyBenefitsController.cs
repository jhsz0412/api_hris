using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/mine")]
[Authorize(Policy = "permission:" + BenefitsPermissions.SelfOwn)]
public sealed class MyBenefitsController(MyBenefitsService mine, BenefitRequestService requests) : ControllerBase
{
    [HttpGet]
    public Task<MyBenefitsView> Get(CancellationToken ct) => mine.GetAsync(ct);

    [HttpGet("evidence")]
    public Task<BenefitEvidence[]> Evidence(CancellationToken ct) => mine.EvidenceAsync(ct);

    [HttpGet("enrollments/{id:guid}/history")]
    public Task<BenefitEnrollmentHistoryView[]> EnrollmentHistory(Guid id, CancellationToken ct) =>
        mine.EnrollmentHistoryAsync(id, ct);

    [HttpGet("requests/{id:guid}/history")]
    public Task<BenefitRequestEventView[]> RequestHistory(Guid id, CancellationToken ct) =>
        mine.RequestHistoryAsync(id, ct);

    [HttpPut("requests/{id:guid}/draft")]
    public Task<BenefitRequestView> Draft(Guid id, BenefitRequestInput input, CancellationToken ct) =>
        requests.SaveDraftAsync(id, input, true, ct, self: true);

    [HttpPut("requests/{id:guid}")]
    public Task<BenefitRequestView> Edit(Guid id, BenefitRequestInput input, CancellationToken ct) =>
        requests.SaveDraftAsync(id, input, false, ct, self: true);

    [HttpPost("requests/{id:guid}/submit")]
    public Task<BenefitRequestView> Submit(Guid id, BenefitSubmitInput input, CancellationToken ct) =>
        requests.SubmitAsync(id, input, ct, self: true);

    [HttpPost("requests/{id:guid}/withdraw")]
    public Task<BenefitRequestView> Withdraw(Guid id, BenefitWithdrawalInput input, CancellationToken ct) =>
        requests.WithdrawOwnAsync(id, input.RowVersion, input.Reason, ct);
}

public sealed record BenefitWithdrawalInput(string Reason, byte[] RowVersion);
