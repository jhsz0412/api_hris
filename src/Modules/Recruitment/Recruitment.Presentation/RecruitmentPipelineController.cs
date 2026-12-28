using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/pipeline")]
public sealed class RecruitmentPipelineController(ApplicationPipelineService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineRead)]
    public Task<PipelineRow[]> List([FromQuery] PipelineFilter filter, CancellationToken ct) =>
        service.ListAsync(filter, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineRead)]
    public Task<PipelineOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineRead)]
    public Task<PipelineDetail> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPut("{id:guid}/transition"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineManage)]
    public async Task<IActionResult> Transition(Guid id, PipelineTransitionInput input, CancellationToken ct)
    {
        await service.ChangeAsync(id, input, ct);
        return NoContent();
    }

    [HttpPost("bulk"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineManage)]
    public Task<PipelineBulkResult[]> Bulk(PipelineBulkInput input, CancellationToken ct) =>
        service.BulkAsync(input, ct);

    [HttpPost("{id:guid}/screening"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineManage)]
    public async Task<IActionResult> Review(Guid id, ScreeningReviewInput input, CancellationToken ct)
    {
        await service.ReviewAsync(id, input, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/recruiter"), Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineManage)]
    public async Task<IActionResult> Assign(Guid id, PipelineAssignmentInput input, CancellationToken ct)
    {
        await service.AssignAsync(id, input, ct);
        return NoContent();
    }

    [HttpGet("vacancies/{vacancyId:guid}/screening")]
    [Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineRead)]
    public Task<ScreeningResponse> Screening(Guid vacancyId, CancellationToken ct) =>
        service.ScreeningAsync(vacancyId, ct);

    [HttpPut("vacancies/{vacancyId:guid}/screening")]
    [Authorize(Policy = "permission:" + RecruitmentPermissions.PipelineManage)]
    public Task<ScreeningResponse> SaveScreening(Guid vacancyId, ScreeningInput input, CancellationToken ct) =>
        service.SaveScreeningAsync(vacancyId, input, ct);
}
