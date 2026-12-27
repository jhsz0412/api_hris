using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/employees/{employeeId:guid}")]
[Authorize(Policy = "permission:employees.manage")]
[Authorize(Policy = "permission:employees.private")]
public sealed class CompanyEmploymentsController(ICompanyEmploymentService employments) : ControllerBase
{
    [HttpPost("transfer")]
    public Task<CompanyEmploymentResponse> Transfer(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct) => employments.TransferAsync(employeeId, request, ct);
    [HttpPost("concurrent-employments")]
    public Task<CompanyEmploymentResponse> Concurrent(Guid employeeId, CrossCompanyEmploymentRequest request, CancellationToken ct) => employments.AddConcurrentAsync(employeeId, request, ct);
    [HttpPost("additional-assignments")]
    public Task<Guid> Assignment(Guid employeeId, AdditionalAssignmentRequest request, CancellationToken ct) => employments.AddAssignmentAsync(employeeId, request, ct);
}
