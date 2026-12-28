using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;
using Organization.Presentation.Models;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/employees/{employeeId:guid}/documents")]
public sealed class EmployeeDocumentsController(EmployeeDocumentService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:employees.documents.read")]
    public Task<EmployeeDocumentResponse[]> List(Guid employeeId, CancellationToken ct) =>
        service.ListAsync(employeeId, ct);

    [HttpGet("{documentId:guid}"), Authorize(Policy = "permission:employees.documents.read")]
    public Task<EmployeeDocumentResponse> Get(Guid employeeId, Guid documentId, CancellationToken ct) =>
        service.GetAsync(employeeId, documentId, ct);

    [HttpPost, Authorize(Policy = "permission:employees.documents.manage")]
    [Consumes("multipart/form-data")]
    public async Task<EmployeeDocumentResponse> Upload(Guid employeeId, [FromForm] EmployeeDocumentUploadForm form,
        CancellationToken ct)
    {
        if (form.File is null) throw new ArgumentException("Select a file to upload.");
        if (form.DocumentTypeId == Guid.Empty) throw new ArgumentException("Select a document type.");
        await using var stream = form.File.OpenReadStream();
        return await service.UploadAsync(employeeId,
            new EmployeeDocumentFileInput(stream, form.File.FileName, form.File.ContentType, form.File.Length),
            form.DocumentTypeId, ParseDateOnly(form.ExpirationDate), ActorId(), ct,
            ParseDateOnly(form.IssueDate, "Issue date"), form.IssuingAuthority, form.Remarks, form.AllowDuplicate);
    }

    [HttpPost("{documentId:guid}/replace"), Authorize(Policy = "permission:employees.documents.manage")]
    [Consumes("multipart/form-data")]
    public async Task<EmployeeDocumentResponse> Replace(Guid employeeId, Guid documentId,
        [FromForm] EmployeeDocumentReplaceForm form, CancellationToken ct)
    {
        if (form.File is null) throw new ArgumentException("Select a file to upload.");
        await using var stream = form.File.OpenReadStream();
        return await service.ReplaceAsync(employeeId, documentId,
            new EmployeeDocumentFileInput(stream, form.File.FileName, form.File.ContentType, form.File.Length),
            ParseDateOnly(form.ExpirationDate), ParseRowVersion(form.RowVersion), ActorId(), ct,
            ParseDateOnly(form.IssueDate, "Issue date"), form.IssuingAuthority, form.Remarks, form.AllowDuplicate);
    }

    [HttpPut("{documentId:guid}"), Authorize(Policy = "permission:employees.documents.manage")]
    public Task<EmployeeDocumentResponse> UpdateMetadata(Guid employeeId, Guid documentId,
        EmployeeDocumentUpdateRequest request, CancellationToken ct) =>
        service.UpdateMetadataAsync(employeeId, documentId, request, ActorId(), ct);

    [HttpPut("{documentId:guid}/status"), Authorize(Policy = "permission:employees.documents.manage")]
    public Task<EmployeeDocumentResponse> SetStatus(Guid employeeId, Guid documentId,
        EmployeeDocumentStatusRequest request, CancellationToken ct) =>
        service.SetStatusAsync(employeeId, documentId, request.Status, request.RowVersion, ActorId(), ct);

    [HttpPost("{documentId:guid}/verification")]
    [Authorize(Policy = "permission:employees.documents.read")]
    [Authorize(Policy = "permission:employees.documents.verify")]
    public Task<EmployeeDocumentResponse> Review(Guid employeeId, Guid documentId,
        EmployeeDocumentVerificationRequest request, CancellationToken ct) =>
        service.ReviewAsync(employeeId, documentId, request, ActorId(), ct);

    [HttpPut("requirements/{documentTypeId:guid}/exemption")]
    [Authorize(Policy = "permission:employees.read")]
    [Authorize(Policy = "permission:employees.documents.requirements.manage")]
    public Task<EmployeeDocumentRequirementExemptionResponse> ExemptRequirement(Guid employeeId,
        Guid documentTypeId, EmployeeDocumentRequirementExemptionRequest request, CancellationToken ct) =>
        service.CreateRequirementExemptionAsync(employeeId, documentTypeId, request, ActorId(), ct);

    [HttpDelete("requirements/exemptions/{exemptionId:guid}")]
    [Authorize(Policy = "permission:employees.read")]
    [Authorize(Policy = "permission:employees.documents.requirements.manage")]
    public async Task<IActionResult> RevokeRequirementExemption(Guid employeeId, Guid exemptionId,
        EmployeeDocumentRequirementExemptionStatusRequest request, CancellationToken ct)
    {
        await service.RevokeRequirementExemptionAsync(employeeId, exemptionId, request.RowVersion,
            ActorId(), ct);
        return NoContent();
    }

    [HttpDelete("{documentId:guid}"), Authorize(Policy = "permission:employees.documents.manage")]
    public async Task<IActionResult> ArchiveLegacyDelete(Guid employeeId, Guid documentId,
        [FromBody] EmployeeDocumentDeleteRequest request, CancellationToken ct)
    {
        await service.ArchiveAsync(employeeId, documentId, request.RowVersion, ActorId(), ct);
        return NoContent();
    }

    [HttpGet("{documentId:guid}/versions/{versionId:guid}/content"), Authorize(Policy = "permission:employees.documents.read")]
    public async Task<IActionResult> Content(Guid employeeId, Guid documentId, Guid versionId,
        [FromQuery] string? disposition, CancellationToken ct)
    {
        var content = await service.GetContentAsync(employeeId, documentId, versionId, ct);
        var inline = !string.Equals(disposition, "attachment", StringComparison.OrdinalIgnoreCase);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ContentDisposition =
            $"{(inline ? "inline" : "attachment")}; filename*=UTF-8''{Uri.EscapeDataString(content.FileName)}";
        return File(content.Content, content.ContentType, enableRangeProcessing: true);
    }

    private Guid? ActorId() => Guid.TryParse(User.FindFirst("sub")?.Value, out var id) ? id : null;

    private static DateOnly? ParseDateOnly(string? value, string label = "Expiration date")
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var date))
            throw new ArgumentException($"{label} is not valid.");
        return date;
    }

    private static byte[]? ParseRowVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new ArgumentException("Row version is not valid.");
        }
    }
}
