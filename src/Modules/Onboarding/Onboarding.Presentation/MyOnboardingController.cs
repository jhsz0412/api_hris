using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Onboarding.Application;

namespace Onboarding.Presentation;

[ApiController]
[Authorize(Policy = "permission:" + OnboardingPermissions.Own)]
[Route("api/onboarding/mine")]
public sealed class MyOnboardingController(EmployeeOnboardingService service) : ControllerBase
{
    [HttpGet]
    public Task<RecordView[]> List(CancellationToken ct) => service.MineAsync(ct);

    [HttpPost("{id:guid}/tasks/{taskId:guid}")]
    public Task<RecordView> ChangeTask(Guid id, Guid taskId, TaskAction input, CancellationToken ct) =>
        service.ChangeMyTaskAsync(id, taskId, input, ct);
}
