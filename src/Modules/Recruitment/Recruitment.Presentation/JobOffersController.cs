using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/offers")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class JobOffersController(JobOfferService service) : ControllerBase
{
    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersRead)]
    public Task<JobOfferWorkspaceOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.OffersRead)]
    public Task<JobOfferItem[]> List([FromQuery] JobOfferFilter filter, CancellationToken ct) =>
        service.ListAsync(filter, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersRead)]
    public Task<JobOfferDetail> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public async Task<IActionResult> Create(JobOfferInput input, CancellationToken ct)
    {
        var saved = await service.SaveAsync(null, input, ct);
        return CreatedAtAction(nameof(Get), new { id = saved.Offer.Id }, saved);
    }

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Update(Guid id, JobOfferInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Submit(Guid id, JobOfferActionInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input, ct);

    [HttpPost("{id:guid}/issue"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Issue(Guid id, JobOfferActionInput input, CancellationToken ct) =>
        service.IssueAsync(id, input, ct);

    [HttpGet("{id:guid}/hiring-options"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage),
     Authorize(Policy = "permission:employees.read")]
    public Task<JobOfferHiringOptions> HiringOptions(Guid id, CancellationToken ct) =>
        service.HiringOptionsAsync(id, ct);

    [HttpPost("{id:guid}/complete-hiring"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage),
     Authorize(Policy = "permission:employees.read")]
    public Task<JobOfferHiringResult> CompleteHiring(Guid id, JobOfferHireInput input, CancellationToken ct) =>
        service.CompleteHiringAsync(id, input, ct);

    [HttpPost("{id:guid}/resend"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Resend(Guid id, CancellationToken ct) => service.ResendAsync(id, ct);

    [HttpPost("{id:guid}/amend"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Amend(Guid id, JobOfferInput input, CancellationToken ct) =>
        service.AmendAsync(id, input, ct);

    [HttpPost("{id:guid}/withdraw"), Authorize(Policy = "permission:" + RecruitmentPermissions.OffersManage)]
    public Task<JobOfferDetail> Withdraw(Guid id, JobOfferActionInput input, CancellationToken ct) =>
        service.WithdrawAsync(id, input, ct);

    [HttpPost("{id:guid}/response"), Authorize(Policy = "permission:" + CareersService.InternalPermission)]
    public Task<JobOfferResponseReceipt> InternalResponse(Guid id, JobOfferResponseInput input, CancellationToken ct) =>
        service.RespondInternalAsync(id, input, ct);
}
