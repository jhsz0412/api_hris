using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Offboarding.Application;

namespace Offboarding.Presentation;

[ApiController]
[Authorize(Policy = "permission:" + OffboardingPermissions.Own)]
[Route("api/offboarding/mine")]
public sealed class MyOffboardingController(OffboardingCaseService service) : ControllerBase
{
    [HttpGet]
    public Task<OffboardingView[]> List(CancellationToken ct) => service.MineAsync(ct);

    [HttpPost("{id:guid}/tasks/{taskId:guid}")]
    public Task<OffboardingView> ChangeTask(Guid id, Guid taskId, TaskAction input, CancellationToken ct) =>
        service.ChangeMyTaskAsync(id, taskId, input, ct);

    [HttpPost("{id:guid}/exit-interview")]
    public Task<OffboardingView> SaveExitInterview(Guid id, ExitInterviewInput input, CancellationToken ct) =>
        service.SaveMyExitInterviewAsync(id, input, ct);
}
