using System.ComponentModel.DataAnnotations;
using Leave.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Leave.Presentation.Controllers;

[ApiController, Route("api/leave/applications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LeaveApplicationsController(LeaveApplicationService service, LeaveSubmissionService submission) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + LeavePermissions.ApplicationsRead)]
    public Task<LeaveApplicationSummary[]> List([FromQuery] int offset, CancellationToken ct) => service.ListAsync(offset, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsRead)]
    public Task<LeaveApplicationOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsRead)]
    public Task<LeaveApplicationDetails> Details(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/approval"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsRead)]
    public Task<LeaveApprovalProgress?> Progress(Guid id, CancellationToken ct) => submission.ProgressAsync(id, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationDetails> Submit(Guid id, LeaveRowVersionInput input, CancellationToken ct) =>
        submission.SubmitAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsCancel)]
    public Task<LeaveApplicationDetails> Cancel(Guid id, CancellationToken ct) => submission.CancelPendingAsync(id, ct);

    [HttpPost("{id:guid}/copy"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationDetails> Copy(Guid id, LeaveDraftInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct, copyFromId: id);

    [HttpPost("preview"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationPreview> Preview(LeaveDraftInput input, CancellationToken ct) => service.PreviewAsync(input, ct);

    [HttpPost, Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationDetails> Create(LeaveDraftInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationDetails> Update(Guid id, LeaveDraftInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] string rowVersion, CancellationToken ct)
    {
        await service.DeleteAsync(id, ParseVersion(rowVersion), ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    [RequestSizeLimit(LeaveApplicationService.MaxAttachmentBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = LeaveApplicationService.MaxAttachmentBytes + 65536)]
    public async Task<LeaveApplicationDetails> Upload(Guid id, [FromForm] LeaveAttachmentUploadForm form, CancellationToken ct)
    {
        var file = form.File;
        if (file.Length is 0 or > LeaveApplicationService.MaxAttachmentBytes)
            throw new ArgumentException("Select an attachment up to 5 MB.");
        await using var stream = file.OpenReadStream();
        return await service.UploadAsync(id, ParseVersion(form.RowVersion), file.FileName, stream, ct);
    }

    [HttpGet("{id:guid}/attachments/{fileId:guid}"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsRead)]
    public async Task<FileContentResult> Download(Guid id, Guid fileId, CancellationToken ct)
    {
        var file = await service.DownloadAsync(id, fileId, ct);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpDelete("{id:guid}/attachments/{fileId:guid}"), Authorize(Policy = "permission:" + LeavePermissions.ApplicationsManage)]
    public Task<LeaveApplicationDetails> Remove(Guid id, Guid fileId, [FromQuery] string rowVersion, CancellationToken ct) =>
        service.RemoveAttachmentAsync(id, fileId, ParseVersion(rowVersion), ct);

    private static byte[] ParseVersion(string version)
    {
        try { return Convert.FromBase64String(version); }
        catch (FormatException) { throw new ArgumentException("The row version is invalid."); }
    }
}

public sealed class LeaveAttachmentUploadForm
{
    [Required] public IFormFile File { get; init; } = null!;
    [Required] public string RowVersion { get; init; } = null!;
}
