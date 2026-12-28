using EmployeeRelations.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations")]
public sealed class EmployeeRelationsReferencesController(EmployeeRelationsReferenceService service) : ControllerBase
{
    [HttpGet("incident-types"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesRead)]
    public Task<EmployeeRelationsReferenceResponse[]> IncidentTypes(CancellationToken ct) =>
        service.ListAsync(EmployeeRelationsReferenceKind.IncidentTypes, ct);

    [HttpPost("incident-types"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CreateIncidentType(EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.IncidentTypes, null, input, ct);

    [HttpPut("incident-types/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> UpdateIncidentType(Guid id, EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.IncidentTypes, id, input, ct);

    [HttpPut("incident-types/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> IncidentTypeStatus(Guid id, EmployeeRelationsReferenceStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(EmployeeRelationsReferenceKind.IncidentTypes, id, input, ct);

    [HttpGet("violation-classifications"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesRead)]
    public Task<EmployeeRelationsReferenceResponse[]> ViolationClassifications(CancellationToken ct) =>
        service.ListAsync(EmployeeRelationsReferenceKind.ViolationClassifications, ct);
    [HttpPost("violation-classifications"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CreateViolationClassification(EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.ViolationClassifications, null, input, ct);
    [HttpPut("violation-classifications/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> UpdateViolationClassification(Guid id, EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.ViolationClassifications, id, input, ct);
    [HttpPut("violation-classifications/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> ViolationClassificationStatus(Guid id, EmployeeRelationsReferenceStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(EmployeeRelationsReferenceKind.ViolationClassifications, id, input, ct);

    [HttpGet("severity-levels"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesRead)]
    public Task<EmployeeRelationsReferenceResponse[]> SeverityLevels(CancellationToken ct) =>
        service.ListAsync(EmployeeRelationsReferenceKind.SeverityLevels, ct);
    [HttpPost("severity-levels"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CreateSeverityLevel(EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.SeverityLevels, null, input, ct);
    [HttpPut("severity-levels/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> UpdateSeverityLevel(Guid id, EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.SeverityLevels, id, input, ct);
    [HttpPut("severity-levels/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> SeverityLevelStatus(Guid id, EmployeeRelationsReferenceStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(EmployeeRelationsReferenceKind.SeverityLevels, id, input, ct);

    [HttpGet("disciplinary-action-types"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesRead)]
    public Task<EmployeeRelationsReferenceResponse[]> DisciplinaryActionTypes(CancellationToken ct) =>
        service.ListAsync(EmployeeRelationsReferenceKind.DisciplinaryActionTypes, ct);
    [HttpPost("disciplinary-action-types"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CreateDisciplinaryActionType(EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.DisciplinaryActionTypes, null, input, ct);
    [HttpPut("disciplinary-action-types/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> UpdateDisciplinaryActionType(Guid id, EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.DisciplinaryActionTypes, id, input, ct);
    [HttpPut("disciplinary-action-types/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> DisciplinaryActionTypeStatus(Guid id, EmployeeRelationsReferenceStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(EmployeeRelationsReferenceKind.DisciplinaryActionTypes, id, input, ct);

    [HttpGet("case-closure-reasons"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesRead)]
    public Task<EmployeeRelationsReferenceResponse[]> CaseClosureReasons(CancellationToken ct) =>
        service.ListAsync(EmployeeRelationsReferenceKind.CaseClosureReasons, ct);
    [HttpPost("case-closure-reasons"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CreateCaseClosureReason(EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.CaseClosureReasons, null, input, ct);
    [HttpPut("case-closure-reasons/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> UpdateCaseClosureReason(Guid id, EmployeeRelationsReferenceInput input, CancellationToken ct) =>
        service.SaveAsync(EmployeeRelationsReferenceKind.CaseClosureReasons, id, input, ct);
    [HttpPut("case-closure-reasons/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPermissions.ReferencesManage)]
    public Task<EmployeeRelationsReferenceResponse> CaseClosureReasonStatus(Guid id, EmployeeRelationsReferenceStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(EmployeeRelationsReferenceKind.CaseClosureReasons, id, input, ct);
}
