using Benefits.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Benefits.Presentation;

[ApiController]
[Route("api/benefits")]
public sealed class BenefitEligibilityController(BenefitEligibilityService service) : ControllerBase
{
    private const string PlansRead = "permission:" + BenefitsPermissions.PlansRead;
    private const string EmployeesRead = "permission:" + BenefitsPermissions.EmployeesRead;
    private const string EmployeesManage = "permission:" + BenefitsPermissions.EmployeesManage;
    private const string Own = "permission:" + BenefitsPermissions.SelfOwn;

    [HttpGet("eligibility/options"), Authorize(Policy = PlansRead)]
    public Task<BenefitDirectoryOptions> Options(CancellationToken ct) => service.DirectoryOptionsAsync(ct);

    [HttpGet("eligibility/employees"), Authorize(Policy = EmployeesRead)]
    public Task<BenefitEmployment[]> Employees(CancellationToken ct) => service.EmployeesAsync(ct);

    [HttpGet("plans/{planId:guid}/preview"), Authorize(Policy = PlansRead)]
    public Task<BenefitEligibilityPreview> Preview(Guid planId, [FromQuery] DateOnly? asOf, CancellationToken ct) =>
        service.PreviewAsync(planId, asOf, ct);

    [HttpGet("eligibility/employees/{employeeId:guid}"), Authorize(Policy = EmployeesRead)]
    public Task<BenefitEligiblePlanView[]> Discover(Guid employeeId, CancellationToken ct) =>
        service.DiscoverAsync(employeeId, ct);

    [HttpGet("eligibility/me"), Authorize(Policy = Own)]
    public Task<BenefitEligiblePlanView[]> DiscoverOwn(CancellationToken ct) => service.DiscoverOwnAsync(ct);

    [HttpGet("plans/{planId:guid}/exceptions"), Authorize(Policy = EmployeesRead)]
    public Task<BenefitEligibilityExceptionView[]> Exceptions(Guid planId, CancellationToken ct) =>
        service.ExceptionsAsync(planId, ct);

    [HttpPost("plans/{planId:guid}/exceptions"), Authorize(Policy = EmployeesManage)]
    public Task<BenefitEligibilityExceptionView> CreateException(Guid planId, BenefitEligibilityExceptionInput input,
        CancellationToken ct) => service.SaveExceptionAsync(planId, null, input, ct);

    [HttpPut("plans/{planId:guid}/exceptions/{id:guid}"), Authorize(Policy = EmployeesManage)]
    public Task<BenefitEligibilityExceptionView> UpdateException(Guid planId, Guid id,
        BenefitEligibilityExceptionInput input, CancellationToken ct) =>
        service.SaveExceptionAsync(planId, id, input, ct);
}
