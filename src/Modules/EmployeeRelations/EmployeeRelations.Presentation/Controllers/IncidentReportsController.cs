using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/incidents")]
public sealed class IncidentReportsController(IncidentReportService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsRead)]
    public Task<IncidentReportResponse[]> List([FromQuery] IncidentReportStatus? status, CancellationToken ct) =>
        service.ListAsync(status, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsRead)]
    public Task<IncidentReportResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsManage)]
    public Task<IncidentReportResponse> Create(IncidentReportInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsManage)]
    public Task<IncidentReportResponse> Update(Guid id, IncidentReportInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsManage)]
    public Task<IncidentReportResponse> Submit(Guid id, [FromBody] IncidentRowVersionInput input, CancellationToken ct) =>
        service.SubmitAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/assess"), Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsAssess)]
    public Task<IncidentReportResponse> Assess(Guid id, IncidentAssessmentInput input, CancellationToken ct) =>
        service.AssessAsync(id, input, ct);

    [HttpPost("{id:guid}/attachments"), Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsManage)]
    public async Task<IncidentAttachmentResponse> Upload(Guid id, IFormFile file, [FromForm] string rowVersion, CancellationToken ct)
    {
        byte[] version;
        try { version = Convert.FromBase64String(rowVersion); }
        catch { throw new ArgumentException("A valid rowVersion is required."); }
        return await service.UploadAttachmentAsync(id, file, version, ct);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/download"),
     Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsRead)]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var attachment = await service.DownloadAttachmentAsync(id, attachmentId, ct);
        return File(attachment.Bytes, attachment.ContentType, attachment.FileName);
    }

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}"),
     Authorize(Policy = "permission:" + EmployeeRelationsIncidentPermissions.IncidentsManage)]
    public async Task<IActionResult> Remove(Guid id, Guid attachmentId, [FromQuery] string rowVersion, CancellationToken ct)
    {
        byte[] version;
        try { version = Convert.FromBase64String(rowVersion); }
        catch { throw new ArgumentException("A valid rowVersion is required."); }
        await service.RemoveAttachmentAsync(id, attachmentId, version, ct);
        return NoContent();
    }
}

public sealed record IncidentRowVersionInput([FromBody] byte[] RowVersion);
