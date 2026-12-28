using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/interviews")]
public sealed class RecruitmentInterviewsController(InterviewService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsRead)]
    public Task<InterviewSummary[]> List([FromQuery] InterviewFilter filter, CancellationToken ct) =>
        service.ListAsync(filter, false, ct);

    [HttpGet("mine"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsOwn)]
    public Task<InterviewSummary[]> Mine([FromQuery] InterviewFilter filter, CancellationToken ct) =>
        service.ListAsync(filter, true, ct);

    [HttpGet("mine/{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsOwn)]
    public Task<InterviewDetail> Mine(Guid id, CancellationToken ct) => service.GetMineAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsRead)]
    public Task<InterviewOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("templates"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsRead)]
    public Task<ScorecardTemplateDto[]> Templates(CancellationToken ct) => service.TemplatesAsync(ct);

    [HttpPost("templates"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public Task<ScorecardTemplateDto> CreateTemplate(ScorecardTemplateInput input, CancellationToken ct) =>
        service.SaveTemplateAsync(null, input, ct);

    [HttpPut("templates/{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public Task<ScorecardTemplateDto> UpdateTemplate(Guid id, ScorecardTemplateInput input, CancellationToken ct) =>
        service.SaveTemplateAsync(id, input, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsRead)]
    public Task<InterviewDetail> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public async Task<IActionResult> Schedule(InterviewScheduleInput input, CancellationToken ct)
    {
        var result = await service.ScheduleAsync(input, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}/reschedule"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public Task<InterviewSummary> Reschedule(Guid id, InterviewChangeInput input, CancellationToken ct) =>
        service.RescheduleAsync(id, input, ct);

    [HttpPut("{id:guid}/cancel"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public async Task<IActionResult> Cancel(Guid id, InterviewCancelInput input, CancellationToken ct)
    {
        await service.CancelAsync(id, input, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/confirmation"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public async Task<IActionResult> Confirm(Guid id, InterviewConfirmationInput input, CancellationToken ct)
    {
        await service.ConfirmAsync(id, input, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/attendance"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsManage)]
    public async Task<IActionResult> Attendance(Guid id, InterviewAttendanceInput input, CancellationToken ct)
    {
        await service.AttendanceAsync(id, input, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/evaluation"), Authorize(Policy = "permission:" + RecruitmentPermissions.InterviewsOwn)]
    public Task<InterviewEvaluationDto> Evaluation(Guid id, InterviewEvaluationInput input, CancellationToken ct) =>
        service.SaveEvaluationAsync(id, input, ct);
}
