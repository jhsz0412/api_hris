using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonnelManagement.Application;
using Approvals.Application;

namespace PersonnelManagement.Presentation.Controllers;

[ApiController, Route("api/personnel/contracts")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmploymentContractsController(EmploymentContractService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractResponse[]> List([FromQuery] EmploymentContractFilter filter, CancellationToken ct) => service.ListAsync(ct, filter);

    [HttpGet("options"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("expiring"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractResponse[]> Expiring([FromQuery] int withinDays, CancellationToken ct) =>
        service.ExpiringAsync(withinDays == 0 ? 30 : withinDays, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<EmploymentContractResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/approval"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<ApprovalConsumerStatus?> Approval(Guid id, CancellationToken ct) => service.ApprovalAsync(id, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Submit(Guid id, ContractVersionInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/confirm-signature"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> ConfirmSignature(Guid id, ContractSignatureInput input, CancellationToken ct) =>
        service.ConfirmSignatureAsync(id, input, ct);

    [HttpPost("{id:guid}/terminate"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Terminate(Guid id, ContractTerminationInput input, CancellationToken ct) =>
        service.TerminateAsync(id, input, ct);

    [HttpPost, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Create(EmploymentContractInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public Task<EmploymentContractResponse> Update(Guid id, EmploymentContractInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        var supplied = rowVersion ?? (Request.Query.ContainsKey("rowVersion") ? string.Empty : null);
        await service.DeleteAsync(id, ParseVersion(supplied), ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    public async Task<IActionResult> Cancel(Guid id, ContractVersionInput input, CancellationToken ct)
    {
        await service.DeleteAsync(id, input.RowVersion, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/versions"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<ContractVersionResponse[]> Versions(Guid id, CancellationToken ct) => service.VersionsAsync(id, ct);

    [HttpGet("{id:guid}/attachments"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public Task<ContractAttachmentResponse[]> Attachments(Guid id, CancellationToken ct) => service.AttachmentsAsync(id, ct);

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
    [RequestSizeLimit(105_906_176), RequestFormLimits(MultipartBodyLengthLimit = 105_906_176)]
    public async Task<ContractAttachmentResponse> Upload(Guid id, [FromForm] ContractAttachmentForm input, CancellationToken ct)
    {
        if (input.File is null) throw new ArgumentException("Select a file to upload.");
        await using var content = input.File.OpenReadStream();
        return await service.UploadAsync(id, new(content, input.File.FileName, input.File.Length), ParseVersion(input.RowVersion), ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/download"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsRead)]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var result = await service.DownloadAsync(id, attachmentId, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(result.Content, result.Attachment.ContentType, result.Attachment.FileName);
    }

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractsManage)]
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

public sealed class ContractAttachmentForm
{
    public Microsoft.AspNetCore.Http.IFormFile? File { get; set; }
    public string? RowVersion { get; set; }
}
