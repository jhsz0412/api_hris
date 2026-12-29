using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Offboarding.Application;

namespace Offboarding.Presentation;

[ApiController]
[Route("api/offboarding/employees")]
public sealed class EmployeeOffboardingController(OffboardingCaseService service) : ControllerBase
{
    private const string Read = "permission:" + OffboardingPermissions.Read;
    private const string Manage = "permission:" + OffboardingPermissions.Manage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<OffboardingView[]> List(Guid? employeeId, CancellationToken ct) => service.ListAsync(employeeId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<OffboardingView> Detail(Guid id, CancellationToken ct) => service.DetailAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<OffboardingOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("options/{employeeId:guid}/templates"), Authorize(Policy = Manage)]
    public Task<ApplicableClearance[]> Applicable(Guid employeeId, Guid reasonId, CancellationToken ct) =>
        service.ApplicableAsync(employeeId, reasonId, ct);

    [HttpPost("{id:guid}/tasks/{taskId:guid}"), Authorize(Policy = Read)]
    public Task<OffboardingView> ChangeTask(Guid id, Guid taskId, TaskAction input, CancellationToken ct) =>
        service.ChangeTaskAsync(id, taskId, input, ct);

    [HttpPost("{id:guid}/exit-interview"), Authorize(Policy = Manage)]
    public Task<OffboardingView> SaveExitInterview(Guid id, ExitInterviewInput input, CancellationToken ct) =>
        service.SaveExitInterviewAsync(id, input, ct);

    [HttpGet("due"), Authorize(Policy = Read)]
    public Task<OffboardingView[]> Due(CancellationToken ct) => service.DueAsync(ct);

    [HttpGet("overview"), Authorize(Policy = Read)]
    public Task<OffboardingOverview> Overview(CancellationToken ct) => service.OverviewAsync(ct);

    [HttpPost("{id:guid}/review"), Authorize(Policy = Manage)]
    public Task<OffboardingView> Review(Guid id, ReviewInput input, CancellationToken ct) =>
        service.ReviewAsync(id, input, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = Manage)]
    public Task<OffboardingView> Cancel(Guid id, CancelInput input, CancellationToken ct) =>
        service.CancelAsync(id, input, ct);

    [HttpPost("{id:guid}/execute"), Authorize(Policy = Manage)]
    public Task<OffboardingView> Execute(Guid id, ExecutionInput input, CancellationToken ct) =>
        service.ExecuteAsync(id, input, ct);

    [HttpPost("{id:guid}/final-pay"), Authorize(Policy = Manage)]
    public Task<OffboardingView> FinalPay(Guid id, FinalPayInput input, CancellationToken ct) =>
        service.ChangeFinalPayAsync(id, input, ct);

    [HttpPost("{id:guid}/obligations/{obligationId:guid}"), Authorize(Policy = Manage)]
    public Task<OffboardingView> ChangeObligation(Guid id, Guid obligationId, ObligationAction input,
        CancellationToken ct) => service.ChangeObligationAsync(id, obligationId, input, ct);

    [HttpPost("{id:guid}/close"), Authorize(Policy = Manage)]
    public Task<OffboardingView> Close(Guid id, ClosureInput input, CancellationToken ct) =>
        service.CloseAsync(id, input, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<OffboardingView> Create(StartOffboarding input, CancellationToken ct) => service.InitializeAsync(input, ct);
}
