using EmployeeRelations.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/investigations")]
public sealed class InvestigationsController(InvestigationService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.InvestigationsRead)]
    public Task<InvestigationResponse[]> List([FromQuery] Guid? caseId, CancellationToken ct) =>
        service.ListAsync(caseId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.InvestigationsRead)]
    public Task<InvestigationResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.InvestigationsManage)]
    public Task<InvestigationResponse> Create(InvestigationInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.InvestigationsManage)]
    public Task<InvestigationResponse> Update(Guid id, InvestigationInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/findings"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.InvestigationsManage)]
    public Task<InvestigationResponse> Finding(Guid id, InvestigationFindingInput input, CancellationToken ct) =>
        service.AddFindingAsync(id, input, ct);

    [HttpGet("/api/employee-relations/decisions"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.DecisionsRead)]
    public Task<NoticeOfDecisionResponse[]> Decisions([FromQuery] Guid? caseId, CancellationToken ct) =>
        service.ListDecisionsAsync(caseId, ct);

    [HttpPost("/api/employee-relations/decisions"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.DecisionsManage)]
    public Task<NoticeOfDecisionResponse> CreateDecision(NoticeOfDecisionInput input, CancellationToken ct) =>
        service.SaveDecisionAsync(null, input, ct);

    [HttpPost("/api/employee-relations/decisions/{id:guid}/status"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.DecisionsIssue)]
    public Task<NoticeOfDecisionResponse> DecisionStatus(Guid id, NoticeOfDecisionStatusInput input, CancellationToken ct) =>
        service.StatusDecisionAsync(id, input, ct);

    [HttpPost("/api/employee-relations/decisions/{id:guid}/submit"), Authorize(Policy = "permission:" + EmployeeRelationsInvestigationPermissions.DecisionsManage)]
    public Task<NoticeOfDecisionResponse> SubmitDecision(Guid id, [FromBody] DecisionSubmissionInput input, CancellationToken ct) =>
        service.SubmitDecisionForApprovalAsync(id, input.RowVersion, ct);
}
