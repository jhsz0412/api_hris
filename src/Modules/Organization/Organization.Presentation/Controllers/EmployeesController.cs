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

    [HttpGet("{id:guid}/completeness"), Authorize(Policy = "permission:employees.read")]
    public Task<EmployeeCompletenessResponse> Completeness(Guid id, CancellationToken ct) =>
        service.GetCompletenessAsync(id, User.HasClaim("permission", "employees.private"), ct);

    [HttpGet("{id:guid}/assignments"), Authorize(Policy = "permission:employees.history.read")]
    public Task<List<EmployeeAssignmentResponse>> Assignments(Guid id, CancellationToken ct) =>
        service.AssignmentsAsync(id, ct);

    [HttpGet("{id:guid}/employment-history"), Authorize(Policy = "permission:employees.history.read")]
    public Task<List<EmployeeEmploymentHistoryResponse>> EmploymentHistory(Guid id, CancellationToken ct) =>
        service.EmploymentHistoryAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Create(EmployeeRequest request, CancellationToken ct) =>
        service.SaveAsync(null, request, ActorId(), ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Update(Guid id, EmployeeRequest request, CancellationToken ct) =>
        service.SaveAsync(id, request, ActorId(), ct);

    [HttpPost("{id:guid}/assignments"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> ChangeAssignment(Guid id, EmployeeAssignmentRequest request, CancellationToken ct) =>
        service.ChangeAssignmentAsync(id, request, ActorId(), ct);

    [HttpPost("{id:guid}/employment-history"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> ChangeEmploymentStatus(Guid id, EmploymentStatusChangeRequest request, CancellationToken ct) =>
        service.ChangeEmploymentStatusAsync(id, request, ActorId(), ct);

    [HttpPost("{id:guid}/archive"), Authorize(Policy = "permission:employees.manage"), Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeResponse> Archive(Guid id, ArchiveRequest request, CancellationToken ct) =>
        service.ArchiveAsync(id, request.RowVersion, ActorId() ?? Guid.Empty, ct);

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue("sub"), out var id) ? id : null;
}
