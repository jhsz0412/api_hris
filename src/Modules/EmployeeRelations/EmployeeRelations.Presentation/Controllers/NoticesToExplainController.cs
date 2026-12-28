using EmployeeRelations.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeRelations.Presentation.Controllers;

[ApiController]
[Route("api/employee-relations/notices")]
public sealed class NoticesToExplainController(NoticeToExplainService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesRead)]
    public Task<NoticeToExplainResponse[]> List(CancellationToken ct) => service.ListAsync(false, ct);

    [HttpGet("my"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.MyNoticesRead)]
    public Task<NoticeToExplainResponse[]> My(CancellationToken ct) => service.ListAsync(true, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesRead)]
    public Task<NoticeToExplainResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesManage)]
    public Task<NoticeToExplainResponse> Create(NoticeToExplainInput input, CancellationToken ct) =>
        service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesManage)]
    public Task<NoticeToExplainResponse> Update(Guid id, NoticeToExplainInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/issue"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesIssue)]
    public Task<NoticeToExplainResponse> Issue(Guid id, NoticeStatusInput input, CancellationToken ct) =>
        service.IssueAsync(id, input, ct);
    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesManage)]
    public Task<NoticeToExplainResponse> Submit(Guid id, [FromBody] NoticeSubmissionInput input, CancellationToken ct) =>
        service.SubmitForApprovalAsync(id, input.RowVersion, ct);

    [HttpPost("{id:guid}/service"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.NoticesIssue)]
    public Task<NoticeToExplainResponse> Service(Guid id, NoticeServiceInput input, CancellationToken ct) =>
        service.ConfirmServiceAsync(id, input, ct);

    [HttpPost("{id:guid}/explanation"), Authorize(Policy = "permission:" + EmployeeRelationsNoticePermissions.MyNoticesRead)]
    public Task<NoticeToExplainResponse> Explanation(Guid id, EmployeeExplanationInput input, CancellationToken ct) =>
        service.SubmitExplanationAsync(id, input, ct);
}
