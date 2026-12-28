using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonnelManagement.Application;

namespace PersonnelManagement.Presentation.Controllers;

[ApiController, Route("api/personnel/contract-types")]
public sealed class ContractTypesController(ContractTypeService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractTypesRead)]
    public Task<PersonnelReferenceTypeResponse[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractTypesRead)]
    public Task<PersonnelReferenceTypeResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractTypesManage)]
    public Task<PersonnelReferenceTypeResponse> Create(PersonnelReferenceTypeInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractTypesManage)]
    public Task<PersonnelReferenceTypeResponse> Update(Guid id, PersonnelReferenceTypeInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:" + PersonnelManagementPermissions.ContractTypesManage)]
    public Task<PersonnelReferenceTypeResponse> Status(Guid id, PersonnelReferenceTypeStatusInput input,
        CancellationToken ct) => service.SetStatusAsync(id, input, ct);
}
