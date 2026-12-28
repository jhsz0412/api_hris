using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/verifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RecruitmentVerificationsController(AssessmentService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsRead)]
    public Task<CandidateVerificationItem[]> List([FromQuery] CandidateVerificationFilter filter, CancellationToken ct) =>
        service.VerificationsAsync(filter, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsRead)]
    public Task<AssessmentOptions> Options(CancellationToken ct) => service.OptionsAsync(true, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsRead)]
    public Task<CandidateVerificationItem> Get(Guid id, CancellationToken ct) => service.VerificationAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsManage)]
    public async Task<IActionResult> Create(CandidateVerificationCreateInput input, CancellationToken ct)
    {
        var result = await service.CreateVerificationAsync(input, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsManage)]
    public Task<CandidateVerificationItem> Update(Guid id, CandidateVerificationUpdateInput input, CancellationToken ct) =>
        service.UpdateVerificationAsync(id, input, ct);

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsManage)]
    public async Task<AssessmentAttachmentItem> Upload(Guid id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length <= 0) throw new ArgumentException("Choose a non-empty verification attachment.");
        await using var content = file.OpenReadStream();
        return await service.UploadVerificationAttachmentAsync(id, new(content, file.Length, file.FileName), ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}"), Authorize(Policy = "permission:" + RecruitmentPermissions.VerificationsRead)]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var file = await service.OpenVerificationAttachmentAsync(id, attachmentId, ct);
        return File(file.Stream, file.ContentType, file.FileName);
    }
}
