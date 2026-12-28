using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/actions")]
public sealed class DisciplinaryActionsController(DisciplinaryActionService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + EmployeeRelationsActionPermissions.ActionsRead)]
    public Task<DisciplinaryActionResponse[]> List([FromQuery] Guid? employeeId, CancellationToken ct) =>
        service.ListAsync(employeeId, ct);

    [HttpPost, Authorize(Policy = "permission:" + EmployeeRelationsActionPermissions.ActionsManage)]
    public Task<DisciplinaryActionResponse> Create(DisciplinaryActionInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsActionPermissions.ActionsManage)]
    public Task<DisciplinaryActionResponse> Update(Guid id, DisciplinaryActionInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/execute"), Authorize(Policy = "permission:" + EmployeeRelationsActionPermissions.ActionsExecute)]
    public Task<DisciplinaryActionResponse> Execute(Guid id, DisciplinaryActionStatusInput input, CancellationToken ct) =>
        service.ExecuteAsync(id, input, ct);
}
