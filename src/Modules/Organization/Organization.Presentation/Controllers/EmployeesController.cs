using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/employees")]
public sealed class EmployeesController(EmployeeService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:employees.read")]
    public Task<IEnumerable<EmployeeResponse>> List(bool includeArchived, CancellationToken ct) =>
        service.ListAsync(includeArchived, User.HasClaim("permission", "employees.private"), ct);

    [HttpGet("directory"), Authorize(Policy = "permission:employees.read")]
    public Task<EmployeePageResponse> Directory([FromQuery] EmployeeDirectoryQuery query, CancellationToken ct) =>
        service.DirectoryAsync(query, User.HasClaim("permission", "employees.private"), ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:employees.read")]
    public Task<EmployeeResponse> Get(Guid id, CancellationToken ct) =>
        service.GetAsync(id, User.HasClaim("permission", "employees.private"), ct);

    [HttpPost, Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Create(EmployeeRequest request, CancellationToken ct) =>
        service.SaveAsync(null, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Update(Guid id, EmployeeRequest request, CancellationToken ct) =>
        service.SaveAsync(id, request, ct);

    [HttpPost("{id:guid}/archive"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Archive(Guid id, ArchiveRequest request, CancellationToken ct) =>
        service.ArchiveAsync(id, request.RowVersion, Guid.Parse(User.FindFirstValue("sub")!), ct);
}
