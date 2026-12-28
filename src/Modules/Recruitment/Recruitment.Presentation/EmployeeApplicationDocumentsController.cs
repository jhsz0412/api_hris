using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Application;

namespace Recruitment.Presentation;

[ApiController, Authorize(Policy = "permission:recruitment.candidates.read"),
 Authorize(Policy = "permission:employees.documents.read"),
 Route("api/recruitment/applications/{applicationId:guid}/employee-documents")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmployeeApplicationDocumentsController(EmployeeApplicationDocumentService service) : ControllerBase
{
    [HttpGet]
    public Task<EmployeeApplicationDocumentItem[]> List(Guid applicationId, CancellationToken ct) =>
        service.ListAsync(applicationId, ct);

    [HttpGet("{documentId:guid}/versions/{versionId:guid}/content")]
    public async Task<IActionResult> Content(Guid applicationId, Guid documentId, Guid versionId,
        CancellationToken ct)
    {
        var document = await service.ContentAsync(applicationId, documentId, versionId, ct);
        return File(document.Content, document.ContentType, document.FileName);
    }
}
