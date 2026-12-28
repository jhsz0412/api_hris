using Approvals.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonnelManagement.Application;

namespace PersonnelManagement.Presentation.Controllers;

[ApiController, Route("api/personnel/movements")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmployeeMovementsController(EmployeeMovementService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public Task<EmployeeMovementResponse[]> List([FromQuery] EmployeeMovementFilter filter, CancellationToken ct) =>
        service.ListAsync(ct, filter);

    [HttpGet("options"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public Task<EmployeeMovementOptions> Options([FromQuery] Guid? targetCompanyId, CancellationToken ct) =>
        service.OptionsAsync(targetCompanyId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public Task<EmployeeMovementResponse> Get(Guid id, CancellationToken ct) =>
        service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public Task<EmployeeMovementResponse> Create(EmployeeMovementInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public Task<EmployeeMovementResponse> Update(Guid id, EmployeeMovementInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public async Task<IActionResult> Cancel(Guid id, MovementVersionInput input, CancellationToken ct)
    {
        await service.CancelAsync(id, input.RowVersion, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/approval"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public Task<ApprovalConsumerStatus?> Approval(Guid id, CancellationToken ct) =>
        service.ApprovalAsync(id, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public Task<EmployeeMovementResponse> Submit(Guid id, MovementVersionInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/retry-execution"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public Task<EmployeeMovementResponse> RetryExecution(Guid id, MovementVersionInput input, CancellationToken ct) =>
        service.RetryExecutionAsync(id, input.RowVersion, ct);

    [HttpGet("{id:guid}/attachments"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public Task<MovementAttachmentResponse[]> Attachments(Guid id, CancellationToken ct) =>
        service.AttachmentsAsync(id, ct);

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    [RequestSizeLimit(105_906_176), RequestFormLimits(MultipartBodyLengthLimit = 105_906_176)]
    public async Task<MovementAttachmentResponse> Upload(Guid id, [FromForm] MovementAttachmentForm input, CancellationToken ct)
    {
        if (input.File is null) throw new ArgumentException("Select a file to upload.");
        await using var content = input.File.OpenReadStream();
        return await service.UploadAsync(id, new(content, input.File.FileName, input.File.Length), ParseVersion(input.RowVersion), ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/download"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsRead)]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var result = await service.DownloadAsync(id, attachmentId, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(result.Content, result.Attachment.ContentType, result.Attachment.FileName);
    }

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.MovementsManage)]
    public async Task<IActionResult> RemoveAttachment(Guid id, Guid attachmentId, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        await service.RemoveAttachmentAsync(id, attachmentId, ParseVersion(rowVersion), ct);
        return NoContent();
    }

    private static byte[] ParseVersion(string? version)
    {
        if (version is null) throw new ArgumentException("The row version is required.");
        try { return Convert.FromBase64String(version); }
        catch (FormatException) { throw new ArgumentException("The row version is invalid."); }
    }
}

public sealed class MovementAttachmentForm
{
    public Microsoft.AspNetCore.Http.IFormFile? File { get; set; }
    public string? RowVersion { get; set; }
}
