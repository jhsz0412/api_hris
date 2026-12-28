using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/assessments")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RecruitmentAssessmentsController(AssessmentService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsRead)]
    public Task<CandidateAssessmentItem[]> List([FromQuery] CandidateAssessmentFilter filter, CancellationToken ct) =>
        service.AssessmentsAsync(filter, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsRead)]
    public Task<AssessmentOptions> Options(CancellationToken ct) => service.OptionsAsync(false, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsRead)]
    public Task<CandidateAssessmentItem> Get(Guid id, CancellationToken ct) => service.AssessmentAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsManage)]
    public async Task<IActionResult> Create(CandidateAssessmentInput input, CancellationToken ct)
    {
        var result = await service.CreateAssessmentAsync(input, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsManage)]
    public Task<CandidateAssessmentItem> Update(Guid id, CandidateAssessmentInput input, CancellationToken ct) =>
        service.UpdateAssessmentAsync(id, input, ct);

    [HttpPut("{id:guid}/result"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsManage)]
    public Task<CandidateAssessmentItem> Result(Guid id, CandidateAssessmentResultInput input, CancellationToken ct) =>
        service.ResultAsync(id, input, ct);

    [HttpPut("{id:guid}/cancel"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsManage)]
    public Task<CandidateAssessmentItem> Cancel(Guid id, CandidateAssessmentCancelInput input, CancellationToken ct) =>
        service.CancelAssessmentAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsManage)]
    public async Task<AssessmentAttachmentItem> Upload(Guid id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length <= 0) throw new ArgumentException("Choose a non-empty assessment attachment.");
        await using var content = file.OpenReadStream();
        return await service.UploadAssessmentAttachmentAsync(id, new(content, file.Length, file.FileName), ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.AssessmentsRead)]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var file = await service.OpenAssessmentAttachmentAsync(id, attachmentId, ct);
        return File(file.Stream, file.ContentType, file.FileName);
    }
}
