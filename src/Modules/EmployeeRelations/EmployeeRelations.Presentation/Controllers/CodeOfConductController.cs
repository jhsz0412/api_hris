using EmployeeRelations.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/code-of-conduct")]
public sealed class CodeOfConductController(CodeOfConductService service) : ControllerBase
{
    [HttpGet("policies"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesRead)]
    public Task<ConductPolicyResponse[]> Policies(CancellationToken ct) => service.ListPoliciesAsync(ct);

    [HttpGet("policies/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesRead)]
    public Task<ConductPolicyResponse> GetPolicy(Guid id, CancellationToken ct) => service.GetPolicyAsync(id, ct);

    [HttpPost("policies"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<ConductPolicyResponse> CreatePolicy(ConductPolicyInput input, CancellationToken ct) =>
        service.SavePolicyAsync(null, input, ct);

    [HttpPut("policies/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<ConductPolicyResponse> UpdatePolicy(Guid id, ConductPolicyInput input, CancellationToken ct) =>
        service.SavePolicyAsync(id, input, ct);

    [HttpPost("policies/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<ConductPolicyResponse> PolicyStatus(Guid id, ConductPolicyStatusInput input, CancellationToken ct) =>
        service.PublishPolicyAsync(id, input, ct);

    [HttpGet("categories"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesRead)]
    public Task<ViolationCategoryResponse[]> Categories(CancellationToken ct) => service.ListCategoriesAsync(ct);

    [HttpPost("categories"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<ViolationCategoryResponse> CreateCategory(ViolationCategoryInput input, CancellationToken ct) =>
        service.SaveCategoryAsync(null, input, ct);

    [HttpPut("categories/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<ViolationCategoryResponse> UpdateCategory(Guid id, ViolationCategoryInput input, CancellationToken ct) =>
        service.SaveCategoryAsync(id, input, ct);

    [HttpGet("offenses"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesRead)]
    public Task<PolicyOffenseResponse[]> Offenses([FromQuery] Guid? categoryId, CancellationToken ct) =>
        service.ListOffensesAsync(categoryId, ct);

    [HttpPost("offenses"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<PolicyOffenseResponse> CreateOffense(PolicyOffenseInput input, CancellationToken ct) =>
        service.SaveOffenseAsync(null, input, ct);

    [HttpPut("offenses/{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsPolicyPermissions.PoliciesManage)]
    public Task<PolicyOffenseResponse> UpdateOffense(Guid id, PolicyOffenseInput input, CancellationToken ct) =>
        service.SaveOffenseAsync(id, input, ct);
}
