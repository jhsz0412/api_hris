using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/memberships")]
public sealed class BenefitMembershipsController(BenefitStatutoryMembershipService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.MembershipsRead;
    private const string Manage = "permission:" + BenefitsPermissions.MembershipsManage;
    private const string Own = "permission:" + BenefitsPermissions.SelfOwn;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitStatutoryMembershipView[]> List([FromQuery] Guid? employeeId, CancellationToken ct) =>
        service.ListAsync(employeeId, ct);

    [HttpGet("me"), Authorize(Policy = Own)]
    public Task<BenefitStatutoryMembershipView[]> ListOwn(CancellationToken ct) => service.ListOwnAsync(ct);

    [HttpPost("{id:guid}/reveal"), Authorize(Policy = "permission:" + BenefitsPermissions.SensitiveRead)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<BenefitMembershipReveal> Reveal(Guid id, CancellationToken ct) => service.RevealAsync(id, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitStatutoryMembershipView> Create(BenefitStatutoryMembershipInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitStatutoryMembershipView> Update(Guid id, BenefitStatutoryMembershipUpdate input,
        CancellationToken ct) => service.UpdateAsync(id, input, ct);
}
