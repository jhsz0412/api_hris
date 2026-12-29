using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Onboarding.Application;

namespace Onboarding.Presentation;

[ApiController]
[Route("api/onboarding/employees")]
public sealed class EmployeeOnboardingController(EmployeeOnboardingService service) : ControllerBase
{
    private const string Read = "permission:" + OnboardingPermissions.Read;
    private const string Manage = "permission:" + OnboardingPermissions.Manage;

    [HttpGet, Authorize(Policy = Read)]
    public Task<RecordView[]> List(Guid? employeeId, CancellationToken ct) => service.ListAsync(employeeId, ct);

    [HttpGet("overview"), Authorize(Policy = Read)]
    public Task<OnboardingOverview> Overview(CancellationToken ct) => service.OverviewAsync(ct);

    [HttpPost("{id:guid}/transition"), Authorize(Policy = Manage)]
    public Task<RecordView> Transition(Guid id, OnboardingTransition input, CancellationToken ct) =>
        service.TransitionAsync(id, input, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = Read)]
    public Task<RecordView> Detail(Guid id, CancellationToken ct) => service.DetailAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = Manage)]
    public Task<InitializationOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("options/{employeeId:guid}/templates"), Authorize(Policy = Manage)]
    public Task<ApplicableTemplate[]> Applicable(Guid employeeId, CancellationToken ct) => service.ApplicableAsync(employeeId, ct);

    [HttpPost("{id:guid}/tasks/{taskId:guid}"), Authorize(Policy = Read)]
    public Task<RecordView> ChangeTask(Guid id, Guid taskId, TaskAction input, CancellationToken ct) =>
        service.ChangeTaskAsync(id, taskId, input, ct);

    [HttpPost, Authorize(Policy = Manage)]
    public Task<RecordView> Initialize(InitializeOnboarding input, CancellationToken ct) => service.InitializeAsync(input, ct);
}
