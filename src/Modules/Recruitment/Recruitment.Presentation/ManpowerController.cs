using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize, Route("api/recruitment/manpower")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManpowerController(ManpowerService service) : ControllerBase
{
    [HttpGet]
    public Task<ManpowerSummary[]> List(bool mine, int offset, CancellationToken ct) => service.ListAsync(mine, offset, ct);

    [HttpGet("options")]
    public Task<ManpowerOptions> Options(bool mine, CancellationToken ct) => service.OptionsAsync(mine, ct);

    [HttpGet("{id:guid}")]
    public Task<ManpowerResponse> Get(Guid id, bool mine, CancellationToken ct) => service.GetAsync(id, mine, ct);

    [HttpPost]
    public Task<ManpowerResponse> Create(bool mine, ManpowerInput input, CancellationToken ct) => service.SaveAsync(null, mine, input, ct);

    [HttpPut("{id:guid}")]
    public Task<ManpowerResponse> Update(Guid id, bool mine, ManpowerInput input, CancellationToken ct) => service.SaveAsync(id, mine, input, ct);

    [HttpPost("{id:guid}/submit")]
    public Task<ManpowerResponse> Submit(Guid id, bool mine, ManpowerCommand input, CancellationToken ct) => service.SubmitAsync(id, mine, input, ct);

    [HttpPost("{id:guid}/return")]
    public Task<ManpowerResponse> Return(Guid id, bool mine, ManpowerCommand input, CancellationToken ct) => service.CloseAsync(id, mine, true, input, ct);

    [HttpPost("{id:guid}/cancel")]
    public Task<ManpowerResponse> Cancel(Guid id, bool mine, ManpowerCommand input, CancellationToken ct) => service.CloseAsync(id, mine, false, input, ct);

    [HttpGet("{id:guid}/approval")]
    public async Task<IActionResult> Approval(Guid id, bool mine, CancellationToken ct) => Ok(await service.ApprovalAsync(id, mine, ct));

    [HttpPost("{id:guid}/attachments")]
    public async Task<ManpowerAttachmentItem> Attach(Guid id, bool mine, IFormFile file, [FromForm] string? rowVersion, CancellationToken ct)
    {
        var version = new byte[8];
        if (!Convert.TryFromBase64String(rowVersion ?? "", version, out var written) || written != version.Length)
            throw new ArgumentException("A valid row version is required.");
        await using var content = file.OpenReadStream();
        return await service.AttachAsync(id, mine, version, new(content, file.Length, file.FileName), ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, bool mine, CancellationToken ct)
    {
        var content = await service.OpenAsync(id, attachmentId, mine, ct);
        return File(content.Stream, content.ContentType, content.FileName);
    }
}
