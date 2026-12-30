using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits/enrollments")]
public sealed class BenefitEnrollmentsController(BenefitEnrollmentService service) : ControllerBase
{
    private const string Read = "permission:" + BenefitsPermissions.EnrollmentsRead;
    private const string Manage = "permission:" + BenefitsPermissions.EnrollmentsManage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<BenefitEnrollmentView[]> List([FromQuery] Guid? employeeId, [FromQuery] Guid? planId,
        CancellationToken ct) => service.ListAsync(employeeId, planId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<BenefitEnrollmentView> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/history"), Authorize(Policy = Read)]
    public Task<BenefitEnrollmentHistoryView[]> History(Guid id, CancellationToken ct) =>
        service.HistoryAsync(id, ct);

    [HttpGet("dependents/{employeeId:guid}"), Authorize(Policy = Read)]
    public Task<BenefitDependent[]> Dependents(Guid employeeId, CancellationToken ct) =>
        service.DependentsAsync(employeeId, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Create(BenefitEnrollmentInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPost("bulk"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentBulkResult> CreateBulk(BenefitEnrollmentBulkInput input, CancellationToken ct) =>
        service.CreateBulkAsync(input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Update(Guid id, BenefitEnrollmentUpdateInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);

    [HttpPost("{id:guid}/activate"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Activate(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "activate", input, ct);

    [HttpPost("{id:guid}/suspend"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Suspend(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "suspend", input, ct);

    [HttpPost("{id:guid}/reactivate"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Reactivate(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "reactivate", input, ct);

    [HttpPost("{id:guid}/expire"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Expire(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "expire", input, ct);

    [HttpPost("{id:guid}/terminate"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Terminate(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "terminate", input, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentView> Cancel(Guid id, BenefitEnrollmentActionInput input, CancellationToken ct) =>
        service.TransitionAsync(id, "cancel", input, ct);

    [HttpPost("{id:guid}/dependents"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentDependentView> AddDependent(Guid id, BenefitEnrollmentDependentInput input,
        CancellationToken ct) => service.AddDependentAsync(id, input, ct);

    [HttpPut("{id:guid}/dependents/{dependentId:guid}"), Authorize(Policy = Manage)]
    public Task<BenefitEnrollmentDependentView> UpdateDependent(Guid id, Guid dependentId,
        BenefitEnrollmentDependentUpdateInput input, CancellationToken ct) =>
        service.UpdateDependentAsync(id, dependentId, input, ct);
}
