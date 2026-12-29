using Approvals.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Offboarding.Application;

namespace Offboarding.Presentation;

[ApiController]
[Route("api/offboarding/requests")]
public sealed class SeparationRequestsController(SeparationRequestService service) : ControllerBase
{
    private const string Read = "permission:" + OffboardingPermissions.RequestsRead;
    private const string Manage = "permission:" + OffboardingPermissions.RequestsManage;
    private const string Own = "permission:" + OffboardingPermissions.Own;

    [HttpGet, Authorize(Policy = Read)]
    public Task<SeparationView[]> List(CancellationToken ct) => service.ListAsync(false, ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<SeparationOptions> Options(CancellationToken ct) => service.OptionsAsync(false, ct);

    [HttpGet("options/{employeeId:guid}/sources"), Authorize(Policy = Manage)]
    public Task<SourceOptions> Sources(Guid employeeId, CancellationToken ct) => service.SourcesAsync(employeeId, false, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<SeparationView> Detail(Guid id, CancellationToken ct) => service.DetailAsync(id, false, ct);

    [HttpGet("{id:guid}/approval"), Authorize(Policy = Read)]
    public Task<ApprovalConsumerStatus?> Progress(Guid id, CancellationToken ct) => service.ProgressAsync(id, false, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<SeparationView> Create(SeparationInput input, CancellationToken ct) => service.SaveAsync(null, input, false, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = Manage)]
    public Task<SeparationView> Update(Guid id, SeparationInput input, CancellationToken ct) => service.SaveAsync(id, input, false, ct);

    [HttpPost("{id:guid}/commands"), Authorize(Policy = Manage)]
    public Task<SeparationView> Command(Guid id, SeparationCommand input, CancellationToken ct) => service.CommandAsync(id, input, false, ct);

    [HttpGet("mine"), Authorize(Policy = Own)]
    public Task<SeparationView[]> Mine(CancellationToken ct) => service.ListAsync(true, ct);

    [HttpGet("mine/options"), Authorize(Policy = Own)]
    public Task<SeparationOptions> MyOptions(CancellationToken ct) => service.OptionsAsync(true, ct);

    [HttpGet("mine/sources"), Authorize(Policy = Own)]
    public Task<SourceOptions> MySources(CancellationToken ct) => service.SourcesAsync(null, true, ct);

    [HttpGet("mine/{id:guid}"), Authorize(Policy = Own)]
    public Task<SeparationView> MyDetail(Guid id, CancellationToken ct) => service.DetailAsync(id, true, ct);

    [HttpGet("mine/{id:guid}/approval"), Authorize(Policy = Own)]
    public Task<ApprovalConsumerStatus?> MyProgress(Guid id, CancellationToken ct) => service.ProgressAsync(id, true, ct);

    [HttpPost("mine"), Authorize(Policy = Own)]
    public Task<SeparationView> CreateMine(SeparationInput input, CancellationToken ct) => service.SaveAsync(null, input, true, ct);

    [HttpPut("mine/{id:guid}"), Authorize(Policy = Own)]
    public Task<SeparationView> UpdateMine(Guid id, SeparationInput input, CancellationToken ct) => service.SaveAsync(id, input, true, ct);

    [HttpPost("mine/{id:guid}/commands"), Authorize(Policy = Own)]
    public Task<SeparationView> CommandMine(Guid id, SeparationCommand input, CancellationToken ct) => service.CommandAsync(id, input, true, ct);
}
