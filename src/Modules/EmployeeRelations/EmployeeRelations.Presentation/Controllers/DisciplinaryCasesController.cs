using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/cases")]
public sealed class DisciplinaryCasesController(DisciplinaryCaseService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesRead)]
    public Task<DisciplinaryCaseResponse[]> List([FromQuery] DisciplinaryCaseStatus? status, CancellationToken ct) =>
        service.ListAsync(status, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesConfidentialRead)]
    public Task<DisciplinaryCaseResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesManage)]
    public Task<DisciplinaryCaseResponse> Create(DisciplinaryCaseInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesManage)]
    public Task<DisciplinaryCaseResponse> Update(Guid id, DisciplinaryCaseInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/assign"), Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesAssign)]
    public Task<DisciplinaryCaseResponse> Assign(Guid id, DisciplinaryCaseAssignmentInput input, CancellationToken ct) =>
        service.AssignAsync(id, input, ct);

    [HttpPost("{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsCasePermissions.CasesManage)]
    public Task<DisciplinaryCaseResponse> Status(Guid id, DisciplinaryCaseStatusInput input, CancellationToken ct) =>
        service.ChangeStatusAsync(id, input, ct);
}
