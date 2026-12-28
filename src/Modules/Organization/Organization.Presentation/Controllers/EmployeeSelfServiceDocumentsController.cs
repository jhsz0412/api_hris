using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.Services;
using Organization.Presentation.Models;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/me")]
[Authorize]
public sealed class EmployeeSelfServiceDocumentsController(
    EmployeeDocumentService documents) : ControllerBase
{
    [HttpGet("completeness"), Authorize(Policy = "permission:employees.documents.self.read")]
    public Task<Organization.Application.DTOs.EmployeeCompletenessResponse> Completeness(CancellationToken ct) =>
        documents.GetSelfCompletenessAsync(ct);

    [HttpGet("documents"), Authorize(Policy = "permission:employees.documents.self.read")]
    public Task<Organization.Application.DTOs.EmployeeDocumentResponse[]> List(CancellationToken ct) =>
        documents.ListSelfAsync(ct);

    [HttpGet("document-types"), Authorize(Policy = "permission:employees.documents.self.read")]
    public Task<Organization.Application.DTOs.EmployeeDocumentTypeResponse[]> DocumentTypes(CancellationToken ct) =>
        documents.ListSelfServiceTypesAsync(ct);

    [HttpPost("documents"), Authorize(Policy = "permission:employees.documents.self.manage")]
    [Consumes("multipart/form-data")]
    public async Task<Organization.Application.DTOs.EmployeeDocumentResponse> Upload(
        [FromForm] EmployeeDocumentUploadForm form, CancellationToken ct)
    {
        if (form.File is null) throw new ArgumentException("Select a file to upload.");
        if (form.DocumentTypeId == Guid.Empty) throw new ArgumentException("Select a document type.");
        await using var stream = form.File.OpenReadStream();
        return await documents.UploadSelfAsync(
            new Organization.Application.DTOs.EmployeeDocumentFileInput(
                stream, form.File.FileName, form.File.ContentType, form.File.Length),
            form.DocumentTypeId, ParseDateOnly(form.ExpirationDate), ActorId(), ct,
            ParseDateOnly(form.IssueDate, "Issue date"), form.IssuingAuthority, form.Remarks,
            form.AllowDuplicate);
    }

    [HttpPost("documents/{documentId:guid}/replace")]
    [Authorize(Policy = "permission:employees.documents.self.manage")]
    [Consumes("multipart/form-data")]
    public async Task<Organization.Application.DTOs.EmployeeDocumentResponse> Replace(Guid documentId,
        [FromForm] EmployeeDocumentReplaceForm form, CancellationToken ct)
    {
        if (form.File is null) throw new ArgumentException("Select a file to upload.");
        await using var stream = form.File.OpenReadStream();
        return await documents.ReplaceSelfAsync(documentId,
            new Organization.Application.DTOs.EmployeeDocumentFileInput(
                stream, form.File.FileName, form.File.ContentType, form.File.Length),
            ParseDateOnly(form.ExpirationDate), ParseRowVersion(form.RowVersion), ActorId(), ct,
            ParseDateOnly(form.IssueDate, "Issue date"), form.IssuingAuthority, form.Remarks,
            form.AllowDuplicate);
    }

    [HttpGet("documents/{documentId:guid}/versions/{versionId:guid}/content")]
    [Authorize(Policy = "permission:employees.documents.self.read")]
    public async Task<IActionResult> Content(Guid documentId, Guid versionId,
        [FromQuery] string? disposition, CancellationToken ct)
    {
        var content = await documents.GetSelfContentAsync(documentId, versionId, ct);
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
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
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
